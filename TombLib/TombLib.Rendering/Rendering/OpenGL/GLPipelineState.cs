using Silk.NET.OpenGL;
using System;

namespace TombLib.Rendering.OpenGL
{
    public class GLPipelineState : IDisposable
    {
        public readonly uint Program;
        public readonly uint VertexShader;
        public readonly uint FragmentShader;
        private readonly GL _gl;

        public GLPipelineState(GLRenderingDevice device, string shaderName)
        {
            _gl = device.GL;

            // Get shader sources
            string vertexSource = GLShaderSources.GetVertexShader(shaderName);
            string fragmentSource = GLShaderSources.GetFragmentShader(shaderName);

            // Compile vertex shader
            VertexShader = _gl.CreateShader(ShaderType.VertexShader);
            _gl.ShaderSource(VertexShader, vertexSource);
            _gl.CompileShader(VertexShader);

            string vertexLog = _gl.GetShaderInfoLog(VertexShader);
            if (!string.IsNullOrWhiteSpace(vertexLog))
            {
                int success;
                _gl.GetShader(VertexShader, ShaderParameterName.CompileStatus, out success);
                if (success == 0)
                {
                    throw new Exception($"Vertex shader '{shaderName}' compilation failed: {vertexLog}");
                }
            }

            // Compile fragment shader
            FragmentShader = _gl.CreateShader(ShaderType.FragmentShader);
            _gl.ShaderSource(FragmentShader, fragmentSource);
            _gl.CompileShader(FragmentShader);

            string fragmentLog = _gl.GetShaderInfoLog(FragmentShader);
            if (!string.IsNullOrWhiteSpace(fragmentLog))
            {
                int success;
                _gl.GetShader(FragmentShader, ShaderParameterName.CompileStatus, out success);
                if (success == 0)
                {
                    throw new Exception($"Fragment shader '{shaderName}' compilation failed: {fragmentLog}");
                }
            }

            // Link program
            Program = _gl.CreateProgram();
            _gl.AttachShader(Program, VertexShader);
            _gl.AttachShader(Program, FragmentShader);
            _gl.LinkProgram(Program);

            string linkLog = _gl.GetProgramInfoLog(Program);
            if (!string.IsNullOrWhiteSpace(linkLog))
            {
                int success;
                _gl.GetProgram(Program, ProgramPropertyARB.LinkStatus, out success);
                if (success == 0)
                {
                    throw new Exception($"Shader program '{shaderName}' linking failed: {linkLog}");
                }
            }
        }

        public void Apply(GL gl)
        {
            gl.UseProgram(Program);
        }

        public void Apply(GL gl, RenderingStateBuffer stateBuffer)
        {
            Apply(gl);
            var glStateBuffer = (GLRenderingStateBuffer)stateBuffer;
            glStateBuffer.Bind(0);

            // Bind uniform buffer to the shader
            uint blockIndex = _gl.GetUniformBlockIndex(Program, "StateBuffer");
            if (blockIndex != uint.MaxValue)
            {
                _gl.UniformBlockBinding(Program, blockIndex, 0);
            }
        }

        public int GetUniformLocation(string name)
        {
            return _gl.GetUniformLocation(Program, name);
        }

        public void SetUniform(string name, int value)
        {
            int location = GetUniformLocation(name);
            if (location >= 0)
            {
                _gl.Uniform1(location, value);
            }
        }

        public void SetUniform(string name, float value)
        {
            int location = GetUniformLocation(name);
            if (location >= 0)
            {
                _gl.Uniform1(location, value);
            }
        }

        public void Dispose()
        {
            _gl.DeleteProgram(Program);
            _gl.DeleteShader(VertexShader);
            _gl.DeleteShader(FragmentShader);
        }
    }
}
