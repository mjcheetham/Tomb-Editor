using Silk.NET.OpenGL;
using System;
using TombLib.Utils;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingTextureAllocator : RenderingTextureAllocator
    {
        public readonly GL GL;
        public readonly uint Texture;

        public GLRenderingTextureAllocator(GLRenderingDevice device, Description description)
            : base(device, description)
        {
            GL = device.GL;

            // Create texture array
            Texture = GL.GenTexture();
            GL.BindTexture(TextureTarget.Texture2DArray, Texture);

            // Allocate storage
            GL.TexImage3D(
                TextureTarget.Texture2DArray,
                0,
                InternalFormat.Rgba8,
                (uint)description.Size.X,
                (uint)description.Size.Y,
                (uint)description.Size.Z,
                0,
                PixelFormat.Bgra,
                PixelType.UnsignedByte,
                IntPtr.Zero);

            // Set texture parameters
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.MirroredRepeat);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.MirroredRepeat);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMaxAnisotropy, 4.0f);

            GL.BindTexture(TextureTarget.Texture2DArray, 0);
        }

        public override void Dispose()
        {
            GL.DeleteTexture(Texture);
        }

        protected override unsafe void UploadTexture(RenderingTexture texture, VectorInt3 pos)
        {
            var width = texture.To.X - texture.From.X;
            var height = texture.To.Y - texture.From.Y;

            // Copy original region to new image with padding
            var originalImage = ImageC.CreateNew(width + 2, height + 2);
            originalImage.CopyFrom(1, 1, texture.Image, texture.From.X, texture.From.Y, width, height);

            // Add 1px padding to prevent border bleeding
            originalImage.SetPixel(0, 0, originalImage.GetPixel(1, 1));
            originalImage.SetPixel(width + 1, 0, originalImage.GetPixel(width, 1));
            originalImage.SetPixel(0, height + 1, originalImage.GetPixel(1, height));
            originalImage.SetPixel(width + 1, height + 1, originalImage.GetPixel(width, height));
            originalImage.CopyFrom(0, 1, originalImage, 1, 1, 1, height);
            originalImage.CopyFrom(width + 1, 1, originalImage, width, 1, 1, height);
            originalImage.CopyFrom(1, 0, originalImage, 1, 1, width, 1);
            originalImage.CopyFrom(1, height + 1, originalImage, 1, height, width, 1);

            // Calculate region bounds with safety clamps
            int left = Math.Max(pos.X, 0);
            int right = Math.Min(pos.X + originalImage.Width, Size.X);
            int top = Math.Max(pos.Y, 0);
            int bottom = Math.Min(pos.Y + originalImage.Height, Size.Y);

            if (left >= right || top >= bottom)
            {
                throw new ArgumentOutOfRangeException(
                    $"texture.From.X = {texture.From.X}, " +
                    $"texture.From.Y = {texture.From.Y}, " +
                    $"texture.To.X = {texture.To.X}, " +
                    $"texture.To.Y = {texture.To.Y}, " +
                    $"pos.X = {pos.X}, " +
                    $"pos.Y = {pos.Y}");
            }

            byte[] data = originalImage.ToByteArray();
            
            GL.BindTexture(TextureTarget.Texture2DArray, Texture);
            fixed (byte* ptr = data)
            {
                GL.TexSubImage3D(
                    TextureTarget.Texture2DArray,
                    0,
                    pos.X, pos.Y, pos.Z,
                    (uint)originalImage.Width, (uint)originalImage.Height, 1,
                    PixelFormat.Bgra,
                    PixelType.UnsignedByte,
                    ptr);
            }
            GL.BindTexture(TextureTarget.Texture2DArray, 0);
        }

        public override unsafe ImageC RetrieveTestImage()
        {
            int bytesPerSlice = Size.X * Size.Y * ImageC.PixelSize;
            byte[] result = new byte[bytesPerSlice * Size.Z];

            GL.BindTexture(TextureTarget.Texture2DArray, Texture);

            fixed (byte* ptr = result)
            {
                GL.GetTexImage(TextureTarget.Texture2DArray, 0, PixelFormat.Bgra, PixelType.UnsignedByte, ptr);
            }

            GL.BindTexture(TextureTarget.Texture2DArray, 0);

            return ImageC.FromByteArray(result, Size.X, Size.Y * Size.Z);
        }
    }
}
