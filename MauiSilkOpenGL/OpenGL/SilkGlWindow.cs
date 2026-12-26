using Silk.NET.Input;
using Silk.NET.Maths;
using Silk.NET.OpenGL;
using Silk.NET.Windowing;
using System;
using System.Diagnostics;
#if WINDOWS
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
#endif
using ISilkWindow = Silk.NET.Windowing.IWindow;
using SilkWindow = Silk.NET.Windowing.Window;

namespace MauiSilkOpenGL.OpenGL;

public class WindowStats
{
    public double Fps { get; set; }
    public double FrameTimeMs { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string State { get; set; } = string.Empty;
}

public class SilkGlWindow : IDisposable
{
    private ISilkWindow? _window;
    private GL? _gl;
    private IInputContext? _inputContext;
    private LabyrinthGlRenderer? _labyrinthRenderer;
    private SpaceDemoGlRenderer? _spaceRenderer;
    private HeaderOverlayRenderer? _headerOverlay;
    private OverlayControlButton _activeOverlayButton = OverlayControlButton.None;
    private bool _isPointerDown;
    private IMouse? _capturedMouse;
    private bool _hasPreviousMousePosition;
    private float _previousMouseX;
    private volatile bool _showOnScreenControls = true;
    private GameSceneMode? _activeSceneMode;
    private Thread? _renderThread;
    public LabyrinthGame Game { get; } = new();
    public SpaceDemoModel Space { get; } = new();
    public GameSceneMode SceneMode { get; private set; } = GameSceneMode.Labyrinth;
    public bool ShowOnScreenControls
    {
        get => _showOnScreenControls;
        set => _showOnScreenControls = value;
    }
    private readonly LabyrinthSoundPlayer _soundPlayer = new();
    private readonly object _lock = new();
    private volatile bool _isClosingRequested = false;

    public SilkGlWindow()
    {
        Game.SoundRequested += _soundPlayer.Play;
        _soundPlayer.PlaybackFinished += Game.NotifySoundPlaybackFinished;
    }

    private int _frameCount;
    private readonly Stopwatch _fpsStopwatch = new();

    public event Action<WindowStats>? StatsUpdated;
    public event Action<string>? StateChanged;
    public event Action<bool>? RunningStateChanged;

    private Timer? _moveTimer = null;
    private Dictionary<Key, bool> _keyStates = new();
    private readonly object _keyLock = new object();
    private Vector2D<int> _framebufferSize;
#if WINDOWS
    private int _screenshotRequested;
#endif

    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return _renderThread != null && _renderThread.IsAlive && !_isClosingRequested;
            }
        }
    }

    public void Launch()
    {
        lock (_lock)
        {
            if (_renderThread != null && _renderThread.IsAlive)
            {
                return;
            }

            _isClosingRequested = false;
            NotifyRunning(true);
            NotifyState("Launching background thread...");

            // Launch Silk.NET window on a dedicated background thread so MAUI UI is never blocked
            _renderThread = new Thread(WindowThreadEntryPoint)
            {
                Name = "Silk.NET-OpenGL-Thread",
                IsBackground = true
            };
            _renderThread.Start();

            _moveTimer = new Timer(_ => MoveTimer() , null, TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50));
        }
    }

    private void MoveTimer()
    {
        lock (_keyLock)
        {


            foreach (var key in _keyStates.Keys.ToList())
            {
                if (!_keyStates[key] || key == Key.Unknown)
                {
                    continue;
                }

                if (SceneMode == GameSceneMode.SpaceDemo)
                {
                    switch (key)
                    {
                        case Key.W:
                        case Key.Up:
                            Space.Rotate(0, -5f);
                            break;
                        case Key.S:
                        case Key.Down:
                            Space.Rotate(0, 5f);
                            break;
                        case Key.A:
                        case Key.Left:
                            Space.Rotate(-5f, 0);
                            break;
                        case Key.D:
                        case Key.Right:
                            Space.Rotate(5f, 0);
                            break;
                        case Key.Q:
                            Space.Zoom(-1f);
                            break;
                        case Key.E:
                            Space.Zoom(1f);
                            break;
                    }
                    return;
                }

                if (SceneMode == GameSceneMode.Labyrinth)
                {
                    switch (key)
                    {
                        case Key.W:
                        case Key.Up:
                            Game.MoveForward(0.1f);
                            break;
                        case Key.S:
                        case Key.Down:
                            Game.MoveForward(-0.1f);
                            break;
                        case Key.A:
                            Game.MoveSideways(0.18f);
                            break;
                        case Key.D:
                            Game.MoveSideways(-0.18f);
                            break;
                        case Key.Left:
                        case Key.Right:
                            Game.Rotate(key == Key.Left ? 9f : -9f);
                            break;
                        case Key.Q:
                            Game.MoveSideways(-0.18f);
                            break;
                        case Key.E:
                            Game.MoveSideways(0.18f);
                            break;
                    }
                }
            }
        }
    }

    public void SetSceneMode(GameSceneMode mode)
    {
        lock (_lock)
            SceneMode = mode;
    }

    public void Stop()
    {
        _isClosingRequested = true;
        NotifyState("Stopping window...");
    }

    private void WindowThreadEntryPoint()
    {
        try
        {
            NotifyState("Creating native Silk.NET GLFW window...");

            var options = WindowOptions.Default;
            options.Title = SceneMode == GameSceneMode.SpaceDemo
                ? LocalizationManager.GetString("StartSpaceDemo")
                : LocalizationManager.GetString("AppName");
            options.Size = new Vector2D<int>(800, 600);
            options.Position = new Vector2D<int>(120, 120);
            options.VSync = true;
            options.PreferredDepthBufferBits = 24;

            // Automatically configure for Desktop (OpenGL 3.3 Core) vs Mobile (OpenGLES 3.0)
            bool isMobile = DeviceInfo.Platform == DevicePlatform.Android || DeviceInfo.Platform == DevicePlatform.iOS;
            if (isMobile)
            {
                options.API = new GraphicsAPI(ContextAPI.OpenGLES, ContextProfile.Core, ContextFlags.Default, new APIVersion(3, 0));
            }
            else
            {
                // Cross-platform modern OpenGL 3.3 Core profile (supported on Windows and macOS)
                options.API = new GraphicsAPI(ContextAPI.OpenGL, ContextProfile.Core, ContextFlags.ForwardCompatible, new APIVersion(3, 3));
            }

            _window = SilkWindow.Create(options);

            _window.Load += OnWindowLoad;
            _window.Render += OnWindowRender;
            _window.FramebufferResize += OnWindowResize;
            _window.Closing += OnWindowClosing;

            NotifyState("Native window initialized, starting event loop");

            // window.Run() starts the GLFW message loop and blocks this background thread until closed
            _window.Run();
        }
        catch (Exception ex)
        {
            NotifyState($"Error: {ex.Message}");
        }
        finally
        {
            CleanupGlBuffers();

            if (_inputContext != null)
            {
                foreach (var keyboard in _inputContext.Keyboards)
                {
                    keyboard.KeyDown -= OnKeyDown;
                    keyboard.KeyUp -= OnKeyUp;
                }
                foreach (var mouse in _inputContext.Mice)
                {
                    mouse.MouseDown -= OnMouseDown;
                    mouse.MouseUp -= OnMouseUp;
                    mouse.MouseMove -= OnMouseMove;
                }
                _inputContext.Dispose();
                _inputContext = null;
            }

            if (_window != null)
            {
                _window.Render -= OnWindowRender;
                _window.FramebufferResize -= OnWindowResize;
                _window.Closing -= OnWindowClosing;

                try
                {
                    _window.Dispose();
                }
                catch
                {
                    // Ignore dispose errors if already destroyed by native loop
                }
                _window = null;
            }

            if (_gl != null)
            {
                try
                {
                    _gl.Dispose();
                }
                catch
                {
                    // Ignore GL dispose errors
                }
                _gl = null;
            }

            NotifyRunning(false);
            NotifyState("Window closed (Idle)");
        }
    }

    private void OnWindowLoad()
    {
        if (_window == null) return;

        if (_framebufferSize.X <= 0 || _framebufferSize.Y <= 0)
            _framebufferSize = _window.Size;

        // Initialize Silk.NET OpenGL API context on the window thread
        _gl = GL.GetApi(_window);

        // Enable Depth Testing for 3D rendering
        _gl.Enable(EnableCap.DepthTest);
        _gl.ClearColor(0.10f, 0.12f, 0.16f, 1.0f); // Sleek modern dark slate background

        EnsureSceneRenderer();
        _headerOverlay = new HeaderOverlayRenderer(_gl);
        _inputContext = _window.CreateInput();
        foreach (var mouse in _inputContext.Mice)
        {
            mouse.MouseDown += OnMouseDown;
            mouse.MouseUp += OnMouseUp;
            mouse.MouseMove += OnMouseMove;
        }
        foreach (var keyboard in _inputContext.Keyboards)
        {
            keyboard.KeyDown += OnKeyDown;
            keyboard.KeyUp += OnKeyUp;
        }

        _fpsStopwatch.Start();
        NotifyState($"OpenGL context active - {SceneMode} ready");
    }

    private void OnWindowResize(Vector2D<int> newSize)
    {
        _framebufferSize = newSize;
        _gl?.Viewport(0, 0, (uint)newSize.X, (uint)newSize.Y);
    }

    private void OnWindowRender(double deltaSeconds)
    {
        // Check if Stop was requested: safely close the window from its own thread
        if (_isClosingRequested)
        {
            _window?.Close();
            return;
        }

        if (_gl == null || _window == null) return;

        if (SceneMode != GameSceneMode.Labyrinth)
            ReleaseMouseLook();

        ApplyOverlayButton(deltaSeconds);
        EnsureSceneRenderer();
        _gl.Clear((uint)(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit));
        if (SceneMode == GameSceneMode.SpaceDemo)
            _spaceRenderer?.Render(_window);
        else
            _labyrinthRenderer?.Render(_window);
        _headerOverlay?.Render(_window, SceneMode, Game, _activeOverlayButton, _showOnScreenControls);

#if WINDOWS
        if (System.Threading.Interlocked.Exchange(ref _screenshotRequested, 0) != 0)
            CaptureScreenshot();
#endif

        // Measure FPS and marshal statistics to MAUI UI thread
        _frameCount++;
        if (_fpsStopwatch.ElapsedMilliseconds >= 500)
        {
            double seconds = _fpsStopwatch.Elapsed.TotalSeconds;
            double fps = _frameCount / seconds;
            double frameTimeMs = deltaSeconds * 1000.0;

            var stats = new WindowStats
            {
                Fps = fps,
                FrameTimeMs = frameTimeMs,
                Width = _window.Size.X,
                Height = _window.Size.Y,
                State = SceneMode == GameSceneMode.SpaceDemo
                    ? "SpaceDemo - rotating planets, orbiting Enterprise and star field"
                    : $"Level {Game.Level} - Diamonds {Game.Collected}/{Game.DiamondGoal} - {Game.Objective}"
            };

            // Marshaling to MAUI UI thread
            try
            {
                MainThread.BeginInvokeOnMainThread(() =>
                {
                    StatsUpdated?.Invoke(stats);
                });
            }
            catch
            {
                // Ignored if UI dispatcher is shutting down
            }

            _frameCount = 0;
            _fpsStopwatch.Restart();
        }
    }

    private void OnWindowClosing()
    {
        CleanupGlBuffers();
    }

    private void EnsureSceneRenderer()
    {
        if (_gl == null || _activeSceneMode == SceneMode)
            return;

        _labyrinthRenderer?.Dispose();
        _spaceRenderer?.Dispose();
        _labyrinthRenderer = null;
        _spaceRenderer = null;
        if (SceneMode == GameSceneMode.SpaceDemo)
            _spaceRenderer = new SpaceDemoGlRenderer(_gl, Space);
        else
            _labyrinthRenderer = new LabyrinthGlRenderer(_gl, Game);
        _activeSceneMode = SceneMode;
    }

    private void OnKeyUp(IKeyboard keyboard, Key key, int keyCode)
    {
        lock (_keyLock)
        {
            _keyStates[key] = false;
        }
    }

    private void OnKeyDown(IKeyboard keyboard, Key key, int keyCode)
    {
        if (key == Key.Escape && _capturedMouse != null)
        {
            ReleaseMouseLook();
            return;
        }

#if WINDOWS
        if (key == Key.F10)
        {
            lock (_keyLock)
            {
                if (!_keyStates.TryGetValue(key, out var wasDown) || !wasDown)
                    System.Threading.Interlocked.Exchange(ref _screenshotRequested, 1);
                _keyStates[key] = true;
            }
            return;
        }
#endif

        lock (_keyLock)
        {
            _keyStates[key] = true;
        }
    }

#if WINDOWS
    private void CaptureScreenshot()
    {
        if (_gl == null)
            return;

        var width = _framebufferSize.X;
        var height = _framebufferSize.Y;
        if (width <= 0 || height <= 0)
        {
            NotifyState("Screenshot could not be captured because the window has no framebuffer.");
            return;
        }

        try
        {
            var pixels = new byte[checked(width * height * 4)];
            unsafe
            {
                fixed (byte* pixelPointer = pixels)
                {
                    _gl.ReadPixels(0, 0, (uint)width, (uint)height, PixelFormat.Rgba, PixelType.UnsignedByte, pixelPointer);
                }
            }

            var rowSize = checked(width * 4);
            var temporaryRow = new byte[rowSize];
            for (var top = 0; top < height / 2; top++)
            {
                var bottom = height - top - 1;
                var topRow = pixels.AsSpan(top * rowSize, rowSize);
                var bottomRow = pixels.AsSpan(bottom * rowSize, rowSize);
                topRow.CopyTo(temporaryRow);
                bottomRow.CopyTo(topRow);
                temporaryRow.AsSpan().CopyTo(bottomRow);
            }

            _ = SaveScreenshotAsync(pixels, (uint)width, (uint)height);
        }
        catch (Exception ex)
        {
            NotifyState($"Screenshot capture failed: {ex.Message}");
            Debug.WriteLine($"Screenshot capture failed: {ex}");
        }
    }

    private async Task SaveScreenshotAsync(byte[] pixels, uint width, uint height)
    {
        try
        {
            var profileDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var fileName = $"Easy3DLabyrinth-{DateTime.Now:yyyyMMdd-HHmmss-fff}.png";
            var filePath = Path.Combine(profileDirectory, fileName);

            using var imageStream = new InMemoryRandomAccessStream();
            var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, imageStream);
            encoder.SetPixelData(
                BitmapPixelFormat.Rgba8,
                BitmapAlphaMode.Ignore,
                width,
                height,
                96,
                96,
                pixels);
            await encoder.FlushAsync();
            imageStream.Seek(0);

            var imageSize = checked((uint)imageStream.Size);
            using var reader = new DataReader(imageStream.GetInputStreamAt(0));
            await reader.LoadAsync(imageSize);
            var imageBytes = new byte[checked((int)imageSize)];
            reader.ReadBytes(imageBytes);
            await File.WriteAllBytesAsync(filePath, imageBytes);

            NotifyState($"Screenshot saved to {filePath}");
            Debug.WriteLine($"Screenshot saved to {filePath}");
        }
        catch (Exception ex)
        {
            NotifyState($"Screenshot save failed: {ex.Message}");
            Debug.WriteLine($"Screenshot save failed: {ex}");
        }
    }
#endif

    private void OnMouseDown(IMouse mouse, Silk.NET.Input.MouseButton button)
    {
        if (button != Silk.NET.Input.MouseButton.Left || _capturedMouse != null)
            return;

        var overlayButton = _showOnScreenControls && _window != null && _headerOverlay != null
            ? _headerOverlay.HitTest(_window, mouse.Position.X, mouse.Position.Y, _showOnScreenControls)
            : OverlayControlButton.None;

        if (SceneMode == GameSceneMode.Labyrinth && overlayButton == OverlayControlButton.None)
        {
            CaptureMouseLook(mouse);
            return;
        }

        if (!_showOnScreenControls || _window == null || _headerOverlay == null)
            return;

        _isPointerDown = true;
        _activeOverlayButton = overlayButton;
    }

    private void OnMouseUp(IMouse mouse, Silk.NET.Input.MouseButton button)
    {
        if (button != Silk.NET.Input.MouseButton.Left)
            return;

        _isPointerDown = false;
        _activeOverlayButton = OverlayControlButton.None;
    }

    private void OnMouseMove(IMouse mouse, System.Numerics.Vector2 position)
    {
        if (_capturedMouse == mouse && SceneMode == GameSceneMode.Labyrinth)
        {
            if (_hasPreviousMousePosition)
            {
                const float degreesPerPixel = 0.15f;
                Game.Rotate(-((position.X - _previousMouseX) * degreesPerPixel));
            }

            _previousMouseX = position.X;
            _hasPreviousMousePosition = true;
            return;
        }

        if (!_isPointerDown || !_showOnScreenControls || _window == null || _headerOverlay == null)
            return;

        _activeOverlayButton = _headerOverlay.HitTest(_window, position.X, position.Y, _showOnScreenControls);
    }

    private void CaptureMouseLook(IMouse mouse)
    {
        if (!mouse.Cursor.IsSupported(CursorMode.Disabled))
        {
            NotifyState("Mouse look is unavailable because this platform does not support cursor capture.");
            return;
        }

        mouse.Cursor.CursorMode = CursorMode.Disabled;
        _capturedMouse = mouse;
        _hasPreviousMousePosition = false;
        _activeOverlayButton = OverlayControlButton.None;
        _isPointerDown = false;
        NotifyState("Mouse look active. Press Escape to release the cursor.");
    }

    private void ReleaseMouseLook()
    {
        if (_capturedMouse == null)
            return;

        _capturedMouse.Cursor.CursorMode = CursorMode.Normal;
        _capturedMouse = null;
        _hasPreviousMousePosition = false;
    }

    private void ApplyOverlayButton(double deltaSeconds)
    {
        if (!_showOnScreenControls)
        {
            _activeOverlayButton = OverlayControlButton.None;
            return;
        }

        var button = _activeOverlayButton;
        if (button == OverlayControlButton.None)
            return;

        var dt = Math.Clamp((float)deltaSeconds, 0f, 0.1f);
        if (SceneMode == GameSceneMode.SpaceDemo)
        {
            const float tiltSpeed = 55f;
            const float turnSpeed = 75f;
            switch (button)
            {
                case OverlayControlButton.Forward:
                    Space.Rotate(0, -tiltSpeed * dt);
                    break;
                case OverlayControlButton.Backward:
                    Space.Rotate(0, tiltSpeed * dt);
                    break;
                case OverlayControlButton.Left:
                    Space.Rotate(-turnSpeed * dt, 0);
                    break;
                case OverlayControlButton.Right:
                    Space.Rotate(turnSpeed * dt, 0);
                    break;
            }
            return;
        }

        const float moveSpeed = 1.15f;
        const float rotateSpeed = 95f;
        switch (button)
        {
            case OverlayControlButton.Forward:
                Game.MoveForward(moveSpeed * dt);
                break;
            case OverlayControlButton.Backward:
                Game.MoveForward(-moveSpeed * dt);
                break;
            case OverlayControlButton.Left:
                Game.Rotate(rotateSpeed * dt);
                break;
            case OverlayControlButton.Right:
                Game.Rotate(-rotateSpeed * dt);
                break;
        }
    }

    private void CleanupGlBuffers()
    {
        lock (_lock)
        {
            ReleaseMouseLook();
            _labyrinthRenderer?.Dispose();
            _spaceRenderer?.Dispose();
            _headerOverlay?.Dispose();
            _labyrinthRenderer = null;
            _spaceRenderer = null;
            _headerOverlay = null;
            _activeOverlayButton = OverlayControlButton.None;
            _isPointerDown = false;
            _activeSceneMode = null;

            _gl?.UseProgram(0);
        }
    }

    private void NotifyState(string state)
    {
        try
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                StateChanged?.Invoke(state);
            });
        }
        catch
        {
            // Ignored if UI dispatcher is shutting down
        }
    }

    private void NotifyRunning(bool isRunning)
    {
        try
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                RunningStateChanged?.Invoke(isRunning);
            });
        }
        catch
        {
            // Ignored if UI dispatcher is shutting down
        }
    }

    public void Dispose()
    {
        Game.SoundRequested -= _soundPlayer.Play;
        _soundPlayer.PlaybackFinished -= Game.NotifySoundPlaybackFinished;
        _soundPlayer.Dispose();
        Stop();
        GC.SuppressFinalize(this);
    }
}
