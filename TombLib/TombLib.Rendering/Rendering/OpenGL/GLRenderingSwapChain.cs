using NLog;
using Silk.NET.OpenGL;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingSwapChain : RenderingSwapChain
    {
        private static readonly Logger logger = LogManager.GetCurrentClassLogger();

        public readonly GLRenderingDevice Device;
        public uint Framebuffer { get; private set; }
        public uint ColorTexture { get; private set; }
        public uint DepthRenderbuffer { get; private set; }
        private IntPtr _windowHandle;
        private bool _antialias;

        public GLRenderingSwapChain(GLRenderingDevice device, Description description)
        {
            Device = device;
            Size = description.Size;
            RenderException = null;
            _windowHandle = description.WindowHandle;
            _antialias = description.Antialias;

            CreateFramebuffer();
        }

        private void CreateFramebuffer()
        {
            var gl = Device.GL;

            // Create framebuffer
            Framebuffer = gl.GenFramebuffer();
            gl.BindFramebuffer(FramebufferTarget.Framebuffer, Framebuffer);

            // Create color texture
            ColorTexture = gl.GenTexture();
            gl.BindTexture(TextureTarget.Texture2D, ColorTexture);
            gl.TexImage2D(TextureTarget.Texture2D, 0, InternalFormat.Rgba8, (uint)Size.X, (uint)Size.Y, 0, PixelFormat.Rgba, PixelType.UnsignedByte, IntPtr.Zero);
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Linear);
            gl.TexParameter(TextureTarget.Texture2D, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            gl.FramebufferTexture2D(FramebufferTarget.Framebuffer, FramebufferAttachment.ColorAttachment0, TextureTarget.Texture2D, ColorTexture, 0);

            // Create depth renderbuffer
            DepthRenderbuffer = gl.GenRenderbuffer();
            gl.BindRenderbuffer(RenderbufferTarget.Renderbuffer, DepthRenderbuffer);
            gl.RenderbufferStorage(RenderbufferTarget.Renderbuffer, InternalFormat.DepthComponent32f, (uint)Size.X, (uint)Size.Y);
            gl.FramebufferRenderbuffer(FramebufferTarget.Framebuffer, FramebufferAttachment.DepthAttachment, RenderbufferTarget.Renderbuffer, DepthRenderbuffer);

            // Check framebuffer completeness
            var status = gl.CheckFramebufferStatus(FramebufferTarget.Framebuffer);
            if (status != GLEnum.FramebufferComplete)
            {
                throw new Exception($"Framebuffer is not complete: {status}");
            }

            gl.BindFramebuffer(FramebufferTarget.Framebuffer, 0);
        }

        public override void Dispose()
        {
            var gl = Device.GL;
            gl.DeleteFramebuffer(Framebuffer);
            gl.DeleteTexture(ColorTexture);
            gl.DeleteRenderbuffer(DepthRenderbuffer);
        }

        public void Bind()
        {
            if (Device.CurrentRenderTarget == this)
                return;
            BindForce();
        }

        public void BindForce()
        {
            var gl = Device.GL;
            gl.BindFramebuffer(FramebufferTarget.Framebuffer, Framebuffer);
            gl.Viewport(0, 0, (uint)Size.X, (uint)Size.Y);
            Device.CurrentRenderTarget = this;
        }

        public override void Clear(Vector4 color)
        {
            Bind();
            var gl = Device.GL;
            gl.ClearColor(color.X, color.Y, color.Z, color.W);
            gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        }

        public override void ClearDepth()
        {
            Bind();
            var gl = Device.GL;
            gl.Clear(ClearBufferMask.DepthBufferBit);
        }

        public override void Present()
        {
            // In OpenGL, we need to blit the framebuffer to the window's default framebuffer
            // This would typically be done through the windowing system
            // For WinForms integration, this is handled by the control
        }

        public override void Resize(VectorInt2 newSize)
        {
            if (newSize.X <= 0 || newSize.Y <= 0)
                return;

            if (Device.CurrentRenderTarget == this)
            {
                Device.CurrentRenderTarget = null;
            }

            Size = newSize;
            
            var gl = Device.GL;
            gl.DeleteFramebuffer(Framebuffer);
            gl.DeleteTexture(ColorTexture);
            gl.DeleteRenderbuffer(DepthRenderbuffer);

            CreateFramebuffer();
        }

        public override unsafe void RenderSprites(RenderingTextureAllocator textureAllocator, bool linearFilter, bool noZ, List<Sprite> sprites)
        {
            if (sprites.Count == 0)
                return;

            var gl = Device.GL;
            Vector2 textureScaling = new Vector2(16777216.0f) / new Vector2(textureAllocator.Size.X, textureAllocator.Size.Y);

            // Build vertex buffer
            int vertexCount = sprites.Count * 6;
            Vector3[] positions = new Vector3[vertexCount];
            Vector4[] colours = new Vector4[vertexCount];
            ulong[] uvws = new ulong[vertexCount];

            // Setup vertices
            int count = sprites.Count;
            for (int i = 0; i < count; ++i)
            {
                Sprite sprite = sprites[i];
                VectorInt3 texPos = textureAllocator.Get(sprite.Texture);
                VectorInt2 texSize = sprite.Texture.To - sprite.Texture.From;
                float depth = sprite.Depth.HasValue ? sprite.Depth.Value : 1.0f;

                positions[i * 6 + 0] = new Vector3(sprite.Pos00.X, sprite.Pos00.Y, depth);
                positions[i * 6 + 2] = positions[i * 6 + 3] = new Vector3(sprite.Pos10.X, sprite.Pos10.Y, depth);
                positions[i * 6 + 1] = positions[i * 6 + 4] = new Vector3(sprite.Pos01.X, sprite.Pos01.Y, depth);
                positions[i * 6 + 5] = new Vector3(sprite.Pos11.X, sprite.Pos11.Y, depth);
                uvws[i * 6 + 1] = uvws[i * 6 + 4] = GLRenderingDevice.CompressUvw(texPos, textureScaling, new Vector2(0.5f, 0.5f));
                uvws[i * 6 + 5] = GLRenderingDevice.CompressUvw(texPos, textureScaling, new Vector2(texSize.X - 0.5f, 0.5f));
                uvws[i * 6 + 0] = GLRenderingDevice.CompressUvw(texPos, textureScaling, new Vector2(0.5f, texSize.Y - 0.5f));
                uvws[i * 6 + 2] = uvws[i * 6 + 3] = GLRenderingDevice.CompressUvw(texPos, textureScaling, new Vector2(texSize.X - 0.5f, texSize.Y - 0.5f));

                for (int j = 0; j < 6; j++)
                    colours[i * 6 + j] = sprite.Tint;
            }

            // Create and bind VAO
            uint vao = gl.GenVertexArray();
            gl.BindVertexArray(vao);

            // Create position buffer
            uint posBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, posBuffer);
            fixed (Vector3* ptr = positions)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertexCount * sizeof(Vector3)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, (uint)sizeof(Vector3), null);

            // Create color buffer
            uint colorBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, colorBuffer);
            fixed (Vector4* ptr = colours)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertexCount * sizeof(Vector4)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribPointer(1, 4, VertexAttribPointerType.Float, false, (uint)sizeof(Vector4), null);

            // Create UV buffer
            uint uvBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, uvBuffer);
            fixed (ulong* ptr = uvws)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertexCount * sizeof(ulong)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribIPointer(2, 2, VertexAttribIType.UnsignedInt, (uint)sizeof(ulong), null);

            // Render
            Bind();
            Device.SpriteShader.Apply(gl);
            
            // Bind texture
            gl.ActiveTexture(TextureUnit.Texture0);
            gl.BindTexture(TextureTarget.Texture2DArray, ((GLRenderingTextureAllocator)textureAllocator).Texture);
            
            // Set sampler
            if (linearFilter)
            {
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            }
            else
            {
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
            }

            // Depth test
            if (noZ)
            {
                gl.Disable(EnableCap.DepthTest);
            }
            else
            {
                gl.Enable(EnableCap.DepthTest);
                gl.DepthFunc(DepthFunction.Lequal);
            }

            // Draw
            gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertexCount);

            // Cleanup
            gl.DeleteVertexArray(vao);
            gl.DeleteBuffer(posBuffer);
            gl.DeleteBuffer(colorBuffer);
            gl.DeleteBuffer(uvBuffer);

            // Reset state
            gl.Enable(EnableCap.DepthTest);
            gl.DepthFunc(DepthFunction.Lequal);
        }

        public override unsafe void RenderGlyphs(RenderingTextureAllocator textureAllocator, List<RenderingFont.GlyphRenderInfo> glyphRenderInfos, List<RectangleInt2> overlays)
        {
            var gl = Device.GL;
            
            Vector2 posScaling = new Vector2(1.0f) / (Size / 2);
            Vector2 posOffset = VectorInt2.FromRounded(posScaling * 0.5f);
            Vector2 textureScaling = new Vector2(16777216.0f) / new Vector2(textureAllocator.Size.X, textureAllocator.Size.Y);

            // Build vertex buffer
            int vertexCount = glyphRenderInfos.Count * 6 + overlays.Count * 6;
            Vector2[] positions = new Vector2[vertexCount];
            ulong[] uvws = new ulong[vertexCount];

            // Setup vertices
            int c = 0;
            for (int i = 0; i < overlays.Count; ++i, ++c)
            {
                var overlay = overlays[i];
                Vector2 posStart = overlay.Start * posScaling + posOffset;
                Vector2 posEnd = (overlay.End + new Vector2(1)) * posScaling + posOffset;

                positions[c * 6 + 0] = new Vector2(posStart.X, posStart.Y);
                positions[c * 6 + 2] = positions[c * 6 + 3] = new Vector2(posEnd.X, posStart.Y);
                positions[c * 6 + 1] = positions[c * 6 + 4] = new Vector2(posStart.X, posEnd.Y);
                positions[c * 6 + 5] = new Vector2(posEnd.X, posEnd.Y);

                uvws[c * 6 + 2] = uvws[c * 6 + 3] =
                uvws[c * 6 + 1] = uvws[c * 6 + 4] =
                uvws[c * 6 + 5] = uvws[c * 6 + 0] = GLRenderingDevice.CompressUvw(VectorInt3.Zero, Vector2.Zero, Vector2.Zero, 1);
            }

            for (int i = 0; i < glyphRenderInfos.Count; ++i, ++c)
            {
                RenderingFont.GlyphRenderInfo info = glyphRenderInfos[i];
                Vector2 posStart = info.PosStart * posScaling + posOffset;
                Vector2 posEnd = (info.PosEnd - new Vector2(1)) * posScaling + posOffset;

                positions[c * 6 + 0] = new Vector2(posStart.X, posStart.Y);
                positions[c * 6 + 2] = positions[c * 6 + 3] = new Vector2(posEnd.X, posStart.Y);
                positions[c * 6 + 1] = positions[c * 6 + 4] = new Vector2(posStart.X, posEnd.Y);
                positions[c * 6 + 5] = new Vector2(posEnd.X, posEnd.Y);

                uvws[c * 6 + 0] = GLRenderingDevice.CompressUvw(info.TexStart, textureScaling, Vector2.Zero);
                uvws[c * 6 + 2] = uvws[c * 6 + 3] = GLRenderingDevice.CompressUvw(info.TexStart, textureScaling, new Vector2(info.TexSize.X - 1, 0));
                uvws[c * 6 + 1] = uvws[c * 6 + 4] = GLRenderingDevice.CompressUvw(info.TexStart, textureScaling, new Vector2(0, info.TexSize.Y - 1));
                uvws[c * 6 + 5] = GLRenderingDevice.CompressUvw(info.TexStart, textureScaling, new Vector2(info.TexSize.X - 1, info.TexSize.Y - 1));
            }

            // Create and bind VAO
            uint vao = gl.GenVertexArray();
            gl.BindVertexArray(vao);

            // Create position buffer
            uint posBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, posBuffer);
            fixed (Vector2* ptr = positions)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertexCount * sizeof(Vector2)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0, 2, VertexAttribPointerType.Float, false, (uint)sizeof(Vector2), null);

            // Create UV buffer
            uint uvBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, uvBuffer);
            fixed (ulong* ptr = uvws)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertexCount * sizeof(ulong)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribIPointer(1, 2, VertexAttribIType.UnsignedInt, (uint)sizeof(ulong), null);

            // Render
            Bind();
            Device.TextShader.Apply(gl);

            // Bind texture
            gl.ActiveTexture(TextureUnit.Texture0);
            gl.BindTexture(TextureTarget.Texture2DArray, ((GLRenderingTextureAllocator)textureAllocator).Texture);
            gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
            gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);

            // Disable depth test for text
            gl.Disable(EnableCap.DepthTest);

            // Draw
            gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)vertexCount);

            // Cleanup
            gl.DeleteVertexArray(vao);
            gl.DeleteBuffer(posBuffer);
            gl.DeleteBuffer(uvBuffer);

            // Reset state
            gl.Enable(EnableCap.DepthTest);
            gl.DepthFunc(DepthFunction.Lequal);
        }
    }
}
