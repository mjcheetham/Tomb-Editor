using Silk.NET.OpenGL;
using System;
using System.Collections.Generic;
using TombLib.LevelData;
using TombLib.LevelData.SectorEnums;
using TombLib.LevelData.SectorStructs;
using TombLib.Utils;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingDrawingRoom : RenderingDrawingRoom
    {
        public readonly GLRenderingDevice Device;
        public readonly uint Texture;
        public readonly RenderingTextureAllocator TextureAllocator;
        public uint VertexArray;
        public uint PositionBuffer;
        public uint ColorBuffer;
        public uint OverlayBuffer;
        public uint UvwAndBlendModeBuffer;
        public uint EditorUvAndSectorTextureBuffer;
        public readonly int VertexCount;
        public bool TexturesInvalidated = false;
        public bool TexturesInvalidatedRetried = false;

        // Keep raw data for garbage collection updates
        private Vector3[] _positions;
        private uint[] _colors;
        private uint[] _overlays;
        private ulong[] _uvwAndBlendModes;
        private uint[] _editorUVAndSectorTexture;

        public unsafe GLRenderingDrawingRoom(GLRenderingDevice device, Description description)
        {
            Device = device;
            Texture = ((GLRenderingTextureAllocator)(description.TextureAllocator)).Texture;
            TextureAllocator = description.TextureAllocator;
            Vector2 textureScaling = new Vector2(16777216.0f) / new Vector2(TextureAllocator.Size.X, TextureAllocator.Size.Y);

            RoomGeometry roomGeometry = description.Room.RoomGeometry;

            // Create buffer
            Vector3 worldPos = description.Room.WorldPos + description.Offset;
            int singleSidedVertexCount = roomGeometry.VertexPositions.Count;
            int vertexCount = VertexCount = singleSidedVertexCount + roomGeometry.DoubleSidedTriangleCount * 3;
            if (vertexCount == 0)
                return;

            _positions = new Vector3[vertexCount];
            _colors = new uint[vertexCount];
            _overlays = new uint[vertexCount];
            _uvwAndBlendModes = new ulong[vertexCount];
            _editorUVAndSectorTexture = new uint[vertexCount];

            // Setup vertices
            for (int i = 0; i < singleSidedVertexCount; ++i)
                _positions[i] = roomGeometry.VertexPositions[i] + worldPos;
            for (int i = 0; i < singleSidedVertexCount; ++i)
                _colors[i] = GLRenderingDevice.CompressColor(roomGeometry.VertexColors[i]);
            for (int i = 0; i < singleSidedVertexCount; ++i)
            {
                Vector2 vertexEditorUv = roomGeometry.VertexEditorUVs[i];
                uint editorUv = 0;
                editorUv |= (uint)((int)vertexEditorUv.X) & 3;
                editorUv |= ((uint)((int)vertexEditorUv.Y) & 3) << 2;
                _editorUVAndSectorTexture[i] = editorUv;
            }
            {
                SectorFaceIdentity lastFaceIdentity = new SectorFaceIdentity(-1, -1, SectorFace.Floor);
                uint lastSectorTexture = 0;
                uint overlay = 0;
                for (int i = 0, triangleCount = singleSidedVertexCount / 3; i < triangleCount; ++i)
                {
                    SectorFaceIdentity currentFaceIdentity = roomGeometry.TriangleSectorInfo[i];
                    if (!lastFaceIdentity.Equals(currentFaceIdentity))
                    {
                        SectorTextureResult result = description.SectorTextureGet(description.Room, currentFaceIdentity.Position.X, currentFaceIdentity.Position.Y, currentFaceIdentity.Face);

                        lastFaceIdentity = currentFaceIdentity;
                        lastSectorTexture = 0;
                        if (result.SectorTexture != SectorTexture.None)
                        { // Use sector texture
                            lastSectorTexture = 0x40 | (((uint)result.SectorTexture - 1) << 8);
                        }
                        else
                        { // Use sector color
                            lastSectorTexture =
                                (((uint)(result.Color.X * 255)) << 8) |
                                (((uint)(result.Color.Y * 255)) << 16) |
                                (((uint)(result.Color.Z * 255)) << 24);
                        }
                        // Highlight / dim sectors
                        if (result.Highlighted) lastSectorTexture |= 0x10;
                        if (result.Dimmed) lastSectorTexture |= 0x20;
                        // Indicate selected textured faces
                        if (result.Selected && roomGeometry.TriangleTextureAreas[i].Texture != null)
                            lastSectorTexture |= 0x80;

                        // Assign overlay color which will be used in geometry mode if face has service texture (e.g. arrows)
                        overlay = GLRenderingDevice.CompressColor(new Vector3(result.Overlay.X, result.Overlay.Y, result.Overlay.Z), (result.Hidden ? 0.4f : 1.0f), false);
                    }
                    _editorUVAndSectorTexture[i * 3 + 0] |= lastSectorTexture;
                    _editorUVAndSectorTexture[i * 3 + 1] |= lastSectorTexture;
                    _editorUVAndSectorTexture[i * 3 + 2] |= lastSectorTexture;

                    _overlays[i * 3 + 0] = overlay;
                    _overlays[i * 3 + 1] = overlay;
                    _overlays[i * 3 + 2] = overlay;
                }
            }

        RetryTexturing:
            ;
            {
                int doubleSidedVertexIndex = singleSidedVertexCount;
                for (int i = 0, triangleCount = singleSidedVertexCount / 3; i < triangleCount; ++i)
                {
                    TextureArea texture = roomGeometry.TriangleTextureAreas[i];

                    if (texture.Texture == null)
                    { // Render as geometry
                        _uvwAndBlendModes[i * 3 + 0] = 1ul << 24;
                        _uvwAndBlendModes[i * 3 + 1] = 1ul << 24;
                        _uvwAndBlendModes[i * 3 + 2] = 1ul << 24;
                    }
                    else if (texture.Texture is TextureInvisible)
                    { // Render as invisible
                        _uvwAndBlendModes[i * 3 + 0] = 0ul << 24;
                        _uvwAndBlendModes[i * 3 + 1] = 0ul << 24;
                        _uvwAndBlendModes[i * 3 + 2] = 0ul << 24;
                    }
                    else
                    {
                        // Render as textured (the texture may turn out to be unavailable)
                        if (texture.Texture.IsUnavailable)
                        { // Texture is unavailable (i.e. file couldn't be loaded)
                            ImageC image = GLRenderingDevice.TextureUnavailable;
                            VectorInt3 position = TextureAllocator.Get(image);
                            _uvwAndBlendModes[i * 3 + 0] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 0]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 1] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 1]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 2] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 2]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                        }
                        else if (texture.TriangleCoordsOutOfBounds)
                        { // Texture is available but coordinates are out of bounds
                            ImageC image = GLRenderingDevice.TextureCoordOutOfBounds;
                            VectorInt3 position = TextureAllocator.Get(image);
                            _uvwAndBlendModes[i * 3 + 0] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 0]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 1] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 1]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 2] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 2]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                        }
                        else if (!texture.ParentArea.IsZero && !texture.ParentArea.Intersects(texture.GetRect()))
                        { // Texture is available but coordinates are out of bounds
                            ImageC image = GLRenderingDevice.TextureCoordOutOfBounds;
                            VectorInt3 position = TextureAllocator.Get(image);
                            _uvwAndBlendModes[i * 3 + 0] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 0]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 1] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 1]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 2] = GLRenderingDevice.CompressUvw(position, textureScaling, Vector2.Abs(roomGeometry.VertexEditorUVs[i * 3 + 2]) * (image.Size - VectorInt2.One) + new Vector2(0.5f), (uint)texture.BlendMode);
                        }
                        else
                        { // Texture is available
                            VectorInt3 position = TextureAllocator.GetForTriangle(texture);
                            _uvwAndBlendModes[i * 3 + 0] = GLRenderingDevice.CompressUvw(position, textureScaling, texture.TexCoord0, (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 1] = GLRenderingDevice.CompressUvw(position, textureScaling, texture.TexCoord1, (uint)texture.BlendMode);
                            _uvwAndBlendModes[i * 3 + 2] = GLRenderingDevice.CompressUvw(position, textureScaling, texture.TexCoord2, (uint)texture.BlendMode);
                        }

                        // Duplicate double sided triangles
                        if (texture.DoubleSided)
                        {
                            _positions[doubleSidedVertexIndex] = _positions[i * 3 + 2];
                            _colors[doubleSidedVertexIndex] = _colors[i * 3 + 2];
                            _overlays[doubleSidedVertexIndex] = _overlays[i * 3 + 2];
                            _uvwAndBlendModes[doubleSidedVertexIndex] = _uvwAndBlendModes[i * 3 + 2];
                            _editorUVAndSectorTexture[doubleSidedVertexIndex++] = _editorUVAndSectorTexture[i * 3 + 2];

                            _positions[doubleSidedVertexIndex] = _positions[i * 3 + 1];
                            _colors[doubleSidedVertexIndex] = _colors[i * 3 + 1];
                            _overlays[doubleSidedVertexIndex] = _overlays[i * 3 + 1];
                            _uvwAndBlendModes[doubleSidedVertexIndex] = _uvwAndBlendModes[i * 3 + 1];
                            _editorUVAndSectorTexture[doubleSidedVertexIndex++] = _editorUVAndSectorTexture[i * 3 + 1];

                            _positions[doubleSidedVertexIndex] = _positions[i * 3 + 0];
                            _colors[doubleSidedVertexIndex] = _colors[i * 3 + 0];
                            _overlays[doubleSidedVertexIndex] = _overlays[i * 3 + 0];
                            _uvwAndBlendModes[doubleSidedVertexIndex] = _uvwAndBlendModes[i * 3 + 0];
                            _editorUVAndSectorTexture[doubleSidedVertexIndex++] = _editorUVAndSectorTexture[i * 3 + 0];
                        }
                    }
                }
                if (doubleSidedVertexIndex != vertexCount)
                    throw new ArgumentException("Double sided triangle count of RoomGeometry is wrong!");

                // Retry texturing once at max
                if (TexturesInvalidated && !TexturesInvalidatedRetried)
                {
                    TexturesInvalidatedRetried = true;
                    goto RetryTexturing;
                }
            }

            // Create GPU resources
            CreateGpuResources();

            TextureAllocator.GarbageCollectionCollectEvent.Add(GarbageCollectTexture);
        }

        private unsafe void CreateGpuResources()
        {
            var gl = Device.GL;

            // Create VAO
            VertexArray = gl.GenVertexArray();
            gl.BindVertexArray(VertexArray);

            // Position buffer (location 0)
            PositionBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, PositionBuffer);
            fixed (Vector3* ptr = _positions)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_positions.Length * sizeof(Vector3)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, (uint)sizeof(Vector3), null);

            // Color buffer (location 1)
            ColorBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, ColorBuffer);
            fixed (uint* ptr = _colors)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_colors.Length * sizeof(uint)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribPointer(1, 4, VertexAttribPointerType.UnsignedByte, true, sizeof(uint), null);

            // Overlay buffer (location 2)
            OverlayBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, OverlayBuffer);
            fixed (uint* ptr = _overlays)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_overlays.Length * sizeof(uint)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(2);
            gl.VertexAttribPointer(2, 4, VertexAttribPointerType.UnsignedByte, true, sizeof(uint), null);

            // UVW and blend mode buffer (location 3)
            UvwAndBlendModeBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, UvwAndBlendModeBuffer);
            fixed (ulong* ptr = _uvwAndBlendModes)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_uvwAndBlendModes.Length * sizeof(ulong)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(3);
            gl.VertexAttribIPointer(3, 2, VertexAttribIType.UnsignedInt, sizeof(ulong), null);

            // Editor UV and sector texture buffer (location 4)
            EditorUvAndSectorTextureBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, EditorUvAndSectorTextureBuffer);
            fixed (uint* ptr = _editorUVAndSectorTexture)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(_editorUVAndSectorTexture.Length * sizeof(uint)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(4);
            gl.VertexAttribIPointer(4, 1, VertexAttribIType.UnsignedInt, sizeof(uint), null);

            gl.BindVertexArray(0);
        }

        public override void Dispose()
        {
            TextureAllocator.GarbageCollectionCollectEvent.Remove(GarbageCollectTexture);
            
            var gl = Device.GL;
            if (VertexArray != 0)
            {
                gl.DeleteVertexArray(VertexArray);
                gl.DeleteBuffer(PositionBuffer);
                gl.DeleteBuffer(ColorBuffer);
                gl.DeleteBuffer(OverlayBuffer);
                gl.DeleteBuffer(UvwAndBlendModeBuffer);
                gl.DeleteBuffer(EditorUvAndSectorTextureBuffer);
            }
        }

        public RenderingTextureAllocator.GarbageCollectionAdjustDelegate GarbageCollectTexture(RenderingTextureAllocator allocator,
            RenderingTextureAllocator.Map map, HashSet<RenderingTextureAllocator.Map.Entry> inOutUsedTextures)
        {
            TexturesInvalidated = true;
            if (VertexArray == 0)
                return null;

            Vector2 textureScaling = new Vector2(16777216.0f) / new Vector2(TextureAllocator.Size.X, TextureAllocator.Size.Y);

            // Collect all used textures
            for (int i = 0; i < VertexCount; ++i)
            {
                if (_uvwAndBlendModes[i] < 0x1000000) // Very small coordinates make no sense, they are used as a placeholder
                    continue;
                var texture = map.Lookup(GLRenderingDevice.UncompressUvw(_uvwAndBlendModes[i], textureScaling));
                if (texture == null)
#if DEBUG
                    throw new ArgumentOutOfRangeException("Texture unrecognized.");
#else
                    continue;
#endif
                inOutUsedTextures.Add(texture);
            }

            // Provide a method to update the buffer with new UV coordinates
            return delegate (RenderingTextureAllocator allocator2, RenderingTextureAllocator.Map map2)
            {
                if (allocator2 == null || map2 == null)
                    return;

                Vector2 textureScaling2 = new Vector2(16777216.0f) / new Vector2(TextureAllocator.Size.X, TextureAllocator.Size.Y);

                // Update data
                for (int i = 0; i < VertexCount; ++i)
                {
                    if (_uvwAndBlendModes[i] < 0x1000000) // Very small coordinates make no sense, they are used as a placeholder
                        continue;
                    var texture = map2.Lookup(GLRenderingDevice.UncompressUvw(_uvwAndBlendModes[i], textureScaling));

                    if (texture != null)
                    {
                        GLRenderingDevice.UncompressUvw(_uvwAndBlendModes[i], texture.Pos, textureScaling, out Vector2 uv, out uint highestBits);
                        _uvwAndBlendModes[i] = GLRenderingDevice.CompressUvw(allocator2.Get(texture.Texture), textureScaling2, uv, highestBits);
                    }
                }

                // Re-upload data
                var gl = Device.GL;
                gl.BindBuffer(BufferTargetARB.ArrayBuffer, UvwAndBlendModeBuffer);
                unsafe
                {
                    fixed (ulong* ptr = _uvwAndBlendModes)
                    {
                        gl.BufferSubData(BufferTargetARB.ArrayBuffer, 0, (nuint)(_uvwAndBlendModes.Length * sizeof(ulong)), ptr);
                    }
                }
                gl.BindBuffer(BufferTargetARB.ArrayBuffer, 0);
            };
        }

        public override void Render(RenderArgs arg)
        {
            if (VertexCount == 0)
                return;

            var gl = Device.GL;

            // Setup state
            ((GLRenderingSwapChain)arg.RenderTarget).Bind();
            Device.RoomShader.Apply(gl, arg.StateBuffer);

            // Set texture sampler
            if (arg.BilinearFilter)
            {
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.LinearMipmapLinear);
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Linear);
            }
            else
            {
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMinFilter, (int)TextureMinFilter.Nearest);
                gl.TexParameter(TextureTarget.Texture2DArray, TextureParameterName.TextureMagFilter, (int)TextureMagFilter.Nearest);
            }

            // Bind textures
            gl.ActiveTexture(TextureUnit.Texture0);
            gl.BindTexture(TextureTarget.Texture2DArray, Texture);
            int roomTexLoc = Device.RoomShader.GetUniformLocation("RoomTexture");
            if (roomTexLoc >= 0) gl.Uniform1(roomTexLoc, 0);

            gl.ActiveTexture(TextureUnit.Texture1);
            gl.BindTexture(TextureTarget.Texture2DArray, Device.SectorTextureArray);
            int sectorTexLoc = Device.RoomShader.GetUniformLocation("SectorTexture");
            if (sectorTexLoc >= 0) gl.Uniform1(sectorTexLoc, 1);

            // Bind VAO and draw
            gl.BindVertexArray(VertexArray);
            gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)VertexCount);
            gl.BindVertexArray(0);
        }
    }
}
