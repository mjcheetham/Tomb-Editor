using Silk.NET.OpenGL;
using System;
using System.Numerics;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingDrawingTest : RenderingDrawingTest
    {
        public readonly GLRenderingDevice Device;
        public readonly uint VertexArray;
        public readonly uint PositionBuffer;
        public readonly uint ColorBuffer;

        public unsafe GLRenderingDrawingTest(GLRenderingDevice device, Description description)
        {
            Device = device;
            var gl = device.GL;

            // Create buffer data
            Vector3[] positions = new Vector3[]
            {
                new Vector3(0.0f, 0.0f, 0.0f),
                new Vector3(0.0f, 1.0f, 0.0f),
                new Vector3(1.0f, 0.0f, 0.0f)
            };

            uint[] colors = new uint[]
            {
                0xff000080,
                0xff008000,
                0xff800000
            };

            // Create VAO
            VertexArray = gl.GenVertexArray();
            gl.BindVertexArray(VertexArray);

            // Create position buffer
            PositionBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, PositionBuffer);
            fixed (Vector3* ptr = positions)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(positions.Length * sizeof(Vector3)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(0);
            gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, (uint)sizeof(Vector3), null);

            // Create color buffer
            ColorBuffer = gl.GenBuffer();
            gl.BindBuffer(BufferTargetARB.ArrayBuffer, ColorBuffer);
            fixed (uint* ptr = colors)
            {
                gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(colors.Length * sizeof(uint)), ptr, BufferUsageARB.StaticDraw);
            }
            gl.EnableVertexAttribArray(1);
            gl.VertexAttribPointer(1, 4, VertexAttribPointerType.UnsignedByte, true, sizeof(uint), null);

            gl.BindVertexArray(0);
        }

        public override void Dispose()
        {
            var gl = Device.GL;
            gl.DeleteVertexArray(VertexArray);
            gl.DeleteBuffer(PositionBuffer);
            gl.DeleteBuffer(ColorBuffer);
        }

        public override void Render(RenderArgs arg)
        {
            // This is a test/placeholder implementation
            // The actual rendering is commented out in the DirectX version as well
        }
    }
}
