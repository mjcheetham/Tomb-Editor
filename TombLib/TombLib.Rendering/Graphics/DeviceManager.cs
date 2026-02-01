using SharpDX.Toolkit.Graphics;
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;
using TombLib.Rendering;

namespace TombLib.Graphics
{
    public class DeviceManager
    {
        // Lazy initialization - call Initialize() before first use
        private static DeviceManager _defaultDeviceManager;
        private static readonly object _lock = new object();

        public static DeviceManager DefaultDeviceManager
        {
            get
            {
                if (_defaultDeviceManager == null)
                {
                    lock (_lock)
                    {
                        _defaultDeviceManager ??= new DeviceManager();
                    }
                }
                return _defaultDeviceManager;
            }
        }

        /// <summary>
        /// Initializes the default device manager with the specified backend.
        /// Must be called before any rendering operations.
        /// </summary>
        public static void Initialize(GraphicsBackend backend = GraphicsBackend.Auto)
        {
            lock (_lock)
            {
                if (_defaultDeviceManager != null)
                    throw new InvalidOperationException("DeviceManager has already been initialized.");
                _defaultDeviceManager = new DeviceManager(backend);
            }
        }

        //public RenderingDevice Device;
        public RenderingDevice Device;
        public GraphicsDevice ___LegacyDevice { get; set; }
        public Dictionary<string, Effect> ___LegacyEffects { get; } = new Dictionary<string, Effect>();
        public SpriteFont ___LegacyFont { get; set; }

        /// <summary>
        /// Gets the graphics backend being used by this device manager.
        /// </summary>
        public GraphicsBackend Backend { get; }

        public DeviceManager() : this(GraphicsBackend.Auto)
        {
        }

        public DeviceManager(GraphicsBackend backend)
        {
            Backend = backend == GraphicsBackend.Auto ? RenderingDeviceFactory.GetDefaultBackend() : backend;
            Device = RenderingDeviceFactory.Create(backend);

            // Recreate legacy environment only for DirectX11 backend
            // Legacy effects use DirectX-specific code and aren't needed for OpenGL
            if (Backend == GraphicsBackend.DirectX11)
            {
                InitializeLegacyEnvironment();
            }
        }

        private void InitializeLegacyEnvironment()
        {
            ___LegacyDevice = GraphicsDevice.New(((Rendering.DirectX11.Dx11RenderingDevice)Device).Device);
            LevelData.ImportedGeometry.Device = ___LegacyDevice;

            // Load legacy effects
            string dir = Path.GetDirectoryName(System.Reflection.Assembly.GetCallingAssembly().Location) + "\\Rendering\\Legacy";

            if (!Directory.Exists(dir))
            {
                MessageBox.Show("Shader files are missing. Please reinstall Tomb Editor.", "Error", MessageBoxButtons.OK);
                throw new FileNotFoundException();
            }

            IEnumerable<string> effectFiles = Directory.EnumerateFiles(dir, "*.fx");
            foreach (string fileName in effectFiles)
            {
                string effectName = Path.GetFileNameWithoutExtension(fileName);
                EffectCompilerResult effect = EffectCompiler.CompileFromFile(fileName);
                if (effect.HasErrors)
                {
                    string errors = "";
                    foreach (var err in effect.Logger.Messages)
                        errors += err + Environment.NewLine;
                    throw new Exception("Could not compile effect '" + fileName + "'" + Environment.NewLine + errors);
                }
                ___LegacyEffects.Add(effectName, new Effect(___LegacyDevice, effect.EffectData));
            }

            // Load legacy font
            SpriteFontData fontData = SpriteFontData.Load(ResourcesC.ResourcesC.font);
            fontData.DefaultCharacter = '\n'; // Don't crash on uncommon Unicode values
            ___LegacyFont = SpriteFont.New(___LegacyDevice, fontData);
        }
    }
}
