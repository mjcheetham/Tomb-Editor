using System;
using System.Runtime.InteropServices;

namespace TombLib.Rendering
{
    /// <summary>
    /// Factory class for creating rendering devices based on the selected graphics backend.
    /// </summary>
    public static class RenderingDeviceFactory
    {
        /// <summary>
        /// Creates a rendering device using the specified graphics backend.
        /// </summary>
        /// <param name="backend">The graphics backend to use.</param>
        /// <returns>A rendering device instance.</returns>
        /// <exception cref="PlatformNotSupportedException">
        /// Thrown when the specified backend is not supported on the current platform.
        /// </exception>
        public static RenderingDevice Create(GraphicsBackend backend = GraphicsBackend.Auto)
        {
            if (backend == GraphicsBackend.Auto)
            {
                backend = GetDefaultBackend();
            }

            return backend switch
            {
                GraphicsBackend.DirectX11 => CreateDirectX11Device(),
                GraphicsBackend.OpenGL => CreateOpenGLDevice(),
                _ => throw new ArgumentOutOfRangeException(nameof(backend), backend, "Unknown graphics backend.")
            };
        }

        /// <summary>
        /// Gets the default graphics backend for the current platform.
        /// </summary>
        public static GraphicsBackend GetDefaultBackend()
        {
            // On Windows, prefer DirectX11; on other platforms, use OpenGL
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                return GraphicsBackend.DirectX11;
            }
            
            return GraphicsBackend.OpenGL;
        }

        /// <summary>
        /// Checks if a specific backend is available on the current platform.
        /// </summary>
        public static bool IsBackendAvailable(GraphicsBackend backend)
        {
            return backend switch
            {
                GraphicsBackend.Auto => true,
                GraphicsBackend.DirectX11 => RuntimeInformation.IsOSPlatform(OSPlatform.Windows),
                GraphicsBackend.OpenGL => true, // OpenGL is available on all platforms
                _ => false
            };
        }

        private static RenderingDevice CreateDirectX11Device()
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                throw new PlatformNotSupportedException("DirectX 11 is only supported on Windows.");
            }

            return new DirectX11.Dx11RenderingDevice();
        }

        private static RenderingDevice CreateOpenGLDevice()
        {
            return new OpenGL.GLRenderingDevice();
        }
    }
}
