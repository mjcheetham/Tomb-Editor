using NLog;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using TombLib.Utils;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingDevice : RenderingDevice
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public const int SectorTextureSize = 256;
        private static readonly Assembly ThisAssembly = Assembly.GetExecutingAssembly();
        public static readonly ImageC TextureUnavailable = ImageC.FromStream(ThisAssembly.GetManifestResourceStream(nameof(TombLib) + "." + nameof(Rendering) + ".SectorTextures.texture_unavailable.png"));
        public static readonly ImageC TextureCoordOutOfBounds = ImageC.FromStream(ThisAssembly.GetManifestResourceStream(nameof(TombLib) + "." + nameof(Rendering) + ".SectorTextures.texture_coord_out_of_bounds.png"));

        public GL GL { get; private set; }
        public GLPipelineState TextShader { get; private set; }
        public GLPipelineState SpriteShader { get; private set; }
        public GLPipelineState RoomShader { get; private set; }
        public uint SectorTextureArray { get; private set; }

        public GLRenderingSwapChain CurrentRenderTarget { get; set; }

        // Shared hidden window for GL context
        private IWindow _sharedWindow;
        private bool _initialized;

        public GLRenderingDevice()
        {
            logger.Info("OpenGL rendering device creating.");

            try
            {
                // Create a hidden window with OpenGL context for resource sharing
                var options = WindowOptions.Default;
                options.Size = new Silk.NET.Maths.Vector2D<int>(1, 1);
                options.Title = "TombLib GL Context";
                options.IsVisible = false;
                options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.Default, new APIVersion(3, 3));

                _sharedWindow = Window.Create(options);
                _sharedWindow.Initialize();

                GL = GL.GetApi(_sharedWindow);
                
                logger.Info($"OpenGL initialized: {GL.GetStringS(StringName.Vendor)} - {GL.GetStringS(StringName.Renderer)}");
                logger.Info($"OpenGL version: {GL.GetStringS(StringName.Version)}");

                InitializeResources();

                _initialized = true;
                logger.Info("OpenGL rendering device created.");
            }
            catch (Exception exc)
            {
                logger.Error(exc, "Failed to create OpenGL rendering device.");
                throw new Exception("Can't create OpenGL device! Exception: " + exc);
            }
        }

        private void InitializeResources()
        {
            // Create shaders
            TextShader = new GLPipelineState(this, "TextShader");
            SpriteShader = new GLPipelineState(this, "SpriteShader");
            RoomShader = new GLPipelineState(this, "RoomShader");

            // Create sector texture array
            CreateSectorTextureArray();

            // Set default state
            ResetState();
        }

        private unsafe void CreateSectorTextureArray()
        {
            string[] sectorTextureNames = Enum.GetNames(typeof(SectorTexture));
            // Skip the first element (None = 0)
            var textureNames = new List<string>();
            for (int i = 1; i < sectorTextureNames.Length; i++)
            {
                textureNames.Add(sectorTextureNames[i]);
            }

            SectorTextureArray = GL.GenTexture();
            GL.BindTexture(TextureTarget.Texture2DArray, SectorTextureArray);

            // Allocate storage for the texture array
            GL.TexImage3D(
                TextureTarget.Texture2DArray,
                0,
                InternalFormat.Rgba8,
                SectorTextureSize,
                SectorTextureSize,
                (uint)textureNames.Count,
                0,
                PixelFormat.Bgra,
                PixelType.UnsignedByte,
                null);

            // Upload each texture
            for (int i = 0; i < textureNames.Count; i++)
            {
                string name = nameof(TombLib) + "." + nameof(Rendering) + ".SectorTextures." + textureNames[i] + ".png";
                using (Stream stream = ThisAssembly.GetManifestResourceStream(name))
                {
                    if (stream == null)
                    {
                        logger.Warn($"Sector texture not found: {name}");
                        continue;
                    }

                    ImageC image = ImageC.FromStream(stream);
                    if (image.Width != SectorTextureSize || image.Height != SectorTextureSize)
                    {
                        throw new ArgumentOutOfRangeException($"The embedded resource '{name}' is not of a valid size.");
                    }

                    byte[] data = image.ToByteArray();
                    fixed (byte* ptr = data)
                    {
                        GL.TexSubImage3D(
                            TextureTarget.Texture2DArray,
                            0,
                            0, 0, i,
                            SectorTextureSize, SectorTextureSize, 1,
                            PixelFormat.Bgra,
                            PixelType.UnsignedByte,
                            ptr);
                    }
                }
            }

            // Set texture parameters
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapS, (int)TextureWrapMode.MirroredRepeat);
            GL.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureWrapT, (int)TextureWrapMode.MirroredRepeat);
            GL.GenerateMipmap(TextureTarget.Texture2DArray);

            GL.BindTexture(TextureTarget.Texture2DArray, 0);
        }

        public void ResetState()
        {
            GL.Enable(EnableCap.DepthTest);
            GL.DepthFunc(DepthFunction.Lequal);
            GL.Enable(EnableCap.CullFace);
            GL.CullFace(TriangleFace.Back);
            GL.Enable(EnableCap.Blend);
            GL.BlendFunc(BlendingFactor.One, BlendingFactor.OneMinusSrcAlpha);
        }

        public override void Dispose()
        {
            if (!_initialized)
                return;

            try
            {
                GL.DeleteTexture(SectorTextureArray);
                TextShader?.Dispose();
                SpriteShader?.Dispose();
                RoomShader?.Dispose();
            }
            finally
            {
                _sharedWindow?.Dispose();
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint CompressColor(Vector3 color, float alpha = 1.0f, bool average = true)
        {
            float multiplier = average ? 128.0f : 255.0f;
            color = Vector3.Max(new Vector3(), Vector3.Min(new Vector3(255.0f), color * multiplier + new Vector3(0.5f)));
            return ((uint)color.X) | (((uint)color.Y) << 8) | (((uint)color.Z) << 16) | ((uint)(MathC.Clamp(alpha, 0, 1) * 255.0f) << 24);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static ulong CompressUvw(VectorInt3 position, Vector2 textureScaling, Vector2 uv, uint highestBits = 0)
        {
            uint blendMode2 = Math.Min(highestBits, 15);
            uint x = (uint)((position.X + uv.X) * textureScaling.X);
            uint y = (uint)((position.Y + uv.Y) * textureScaling.Y);
            return x | ((ulong)y << 24) | ((ulong)position.Z << 48) | ((ulong)blendMode2 << 60);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static VectorInt3 UncompressUvw(ulong value, Vector2 textureScaling)
        {
            Vector2 uv = new Vector2(value & 0xFFFFFF, (value >> 24) & 0xFFFFFF) / textureScaling;
            int w = (int)((value >> 48) & 0x3FF);
            return new VectorInt3((int)uv.X, (int)uv.Y, w);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void UncompressUvw(ulong value, VectorInt3 position, Vector2 textureScaling, out Vector2 uv, out uint highestBits)
        {
            uv = new Vector2(value & 0xFFFFFF, (value >> 24) & 0xFFFFFF) / textureScaling.X - new Vector2(position.X, position.Y);
            highestBits = (uint)(value >> 60);
        }

        public VectorInt3 GetAvailableTextureAllocatorSize(VectorInt3 size)
        {
            if (size.Z < RenderingTextureAllocator.MinimumPageCount)
                return size;

            logger.Info($"Trying to reserve {size.Z} {size.X}x{size.Y} pages of texture memory...");

            int maxArrayLayers;
            GL.GetInteger(GetPName.MaxArrayTextureLayers, out maxArrayLayers);

            int currentPageCount = Math.Min(size.Z, maxArrayLayers);

            while (currentPageCount >= RenderingTextureAllocator.MinimumPageCount)
            {
                try
                {
                    // Try to allocate texture storage
                    uint testTexture = GL.GenTexture();
                    GL.BindTexture(TextureTarget.Texture2DArray, testTexture);

                    GL.TexImage3D(
                        TextureTarget.Texture2DArray,
                        0,
                        InternalFormat.Rgba8,
                        (uint)size.X,
                        (uint)size.Y,
                        (uint)currentPageCount,
                        0,
                        PixelFormat.Rgba,
                        PixelType.UnsignedByte,
                        IntPtr.Zero);

                    var error = GL.GetError();
                    GL.DeleteTexture(testTexture);

                    if (error == GLEnum.NoError)
                    {
                        logger.Info($"{currentPageCount} texture pages were successfully reserved.");
                        return new VectorInt3(size.X, size.Y, currentPageCount);
                    }

                    logger.Warn($"Not enough memory to allocate {currentPageCount} texture pages. Trying to reduce page count...");
                    currentPageCount -= 2;
                }
                catch
                {
                    currentPageCount -= 2;
                }
            }

            throw new NotSupportedException("Video system does not have enough video memory to create texture array. Please upgrade your graphics adapter.");
        }

        public override RenderingSwapChain CreateSwapChain(RenderingSwapChain.Description description)
        {
            return new GLRenderingSwapChain(this, description);
        }

        public override RenderingDrawingTest CreateDrawingTest(RenderingDrawingTest.Description description)
        {
            return new GLRenderingDrawingTest(this, description);
        }

        public override RenderingDrawingRoom CreateDrawingRoom(RenderingDrawingRoom.Description description)
        {
            return new GLRenderingDrawingRoom(this, description);
        }

        public override RenderingTextureAllocator CreateTextureAllocator(RenderingTextureAllocator.Description description)
        {
            description.Size = GetAvailableTextureAllocatorSize(description.Size);
            return new GLRenderingTextureAllocator(this, description);
        }

        public override RenderingFont CreateFont(RenderingFont.Description description)
        {
            return new RenderingFont(description);
        }

        public override RenderingStateBuffer CreateStateBuffer()
        {
            return new GLRenderingStateBuffer(this);
        }
    }
}
