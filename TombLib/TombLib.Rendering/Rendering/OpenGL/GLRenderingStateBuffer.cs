using Silk.NET.OpenGL;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TombLib.Rendering.OpenGL
{
    public class GLRenderingStateBuffer : RenderingStateBuffer
    {
        // Layout matches the DirectX constant buffer for compatibility
        [StructLayout(LayoutKind.Explicit)]
        public struct UniformBufferLayout
        {
            [FieldOffset(0)]
            public Matrix4x4 TransformMatrix;
            [FieldOffset(64)]
            public float RoomGridLineWidth;
            [FieldOffset(68)]
            public int RoomGridForce;
            [FieldOffset(72)]
            public int RoomDisableVertexColors;
            [FieldOffset(76)]
            public int ShowExtraBlendingModes;
            [FieldOffset(80)]
            public int ShowLightingWhiteTextureOnly;
            [FieldOffset(84)]
            public int LightMode;
        };

        public static readonly int Size = ((Marshal.SizeOf(typeof(UniformBufferLayout)) + 15) / 16) * 16;

        public readonly GL GL;
        public readonly uint UniformBuffer;

        public GLRenderingStateBuffer(GLRenderingDevice device)
        {
            GL = device.GL;

            // Create uniform buffer object
            UniformBuffer = GL.GenBuffer();
            GL.BindBuffer(BufferTargetARB.UniformBuffer, UniformBuffer);
            GL.BufferData(BufferTargetARB.UniformBuffer, (nuint)Size, null, BufferUsageARB.DynamicDraw);
            GL.BindBuffer(BufferTargetARB.UniformBuffer, 0);
        }

        public override void Dispose()
        {
            GL.DeleteBuffer(UniformBuffer);
        }

        public override unsafe void Set(RenderingState State)
        {
            UniformBufferLayout buffer;
            buffer.TransformMatrix = State.TransformMatrix;
            buffer.RoomGridLineWidth = State.RoomGridLineWidth;
            buffer.RoomGridForce = State.RoomGridForce ? 1 : 0;
            buffer.RoomDisableVertexColors = State.RoomDisableVertexColors ? 1 : 0;
            buffer.ShowExtraBlendingModes = State.ShowExtraBlendingModes ? 1 : 0;
            buffer.ShowLightingWhiteTextureOnly = State.ShowLightingWhiteTextureOnly ? 1 : 0;
            buffer.LightMode = State.LightMode;

            GL.BindBuffer(BufferTargetARB.UniformBuffer, UniformBuffer);
            GL.BufferSubData(BufferTargetARB.UniformBuffer, 0, (nuint)Marshal.SizeOf<UniformBufferLayout>(), &buffer);
            GL.BindBuffer(BufferTargetARB.UniformBuffer, 0);
        }

        public void Bind(uint bindingPoint = 0)
        {
            GL.BindBufferBase(BufferTargetARB.UniformBuffer, bindingPoint, UniformBuffer);
        }
    }
}
