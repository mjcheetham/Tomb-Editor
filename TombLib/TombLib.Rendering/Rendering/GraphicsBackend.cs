namespace TombLib.Rendering
{
    /// <summary>
    /// Specifies the graphics backend to use for rendering.
    /// </summary>
    public enum GraphicsBackend
    {
        /// <summary>
        /// Automatically select the best available backend for the current platform.
        /// Windows: DirectX11, other platforms: OpenGL.
        /// </summary>
        Auto,

        /// <summary>
        /// Use DirectX 11 for rendering (Windows only).
        /// </summary>
        DirectX11,

        /// <summary>
        /// Use OpenGL for rendering (cross-platform).
        /// </summary>
        OpenGL
    }
}
