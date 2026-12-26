# Eeasy 3D Labyrinth

**Eeasy 3D Labyrinth** is a 3D game for Android and Windows, built with .NET MAUI and OpenGL. Explore procedurally generated corridors, collect diamonds to unlock the exit, and use its oval teleport pad to progress through harder levels.

## Gameplay and controls

- On Windows, launch the native Silk.NET window. **W/S** moves, **A/D** or left/right turns, and **Q/E** strafes. The on-page and Android turn buttons follow the same left/right direction.
- Android uses a native OpenGL ES surface with on-screen movement controls. Use Back or Close to return.
- Labyrinth level length and diamond count increase with progression. Movement is constrained to generated corridor cells, collectibles update the mesh, and the exit becomes a compact oval floor pad when unlocked. Stepping onto it plays the level-complete sound; the alien-disappearance sound plays as the teleport beam starts, followed by the alien-appearance sound on arrival at the next level.
- The labyrinth uses the original Xamarin image textures for its floors, ceilings, walls, special start/exit tiles, and diamonds.

## Architecture

`LabyrinthGame` owns the platform-neutral maze, movement, collision, collection, and level rules. It exposes consistent snapshots for rendering. `LabyrinthMesh` groups textured floors, ceilings, walls, and diamonds into material batches while building the exit pad from colored geometry. `LabyrinthTextureLoader` reads the packaged original images and decodes them for both renderers.

On Windows and Mac Catalyst, `SilkGlWindow` runs its Silk.NET event loop and OpenGL renderer on a dedicated thread, keeping MAUI responsive. On Android, a native `GLSurfaceView` renders the same game model with OpenGL ES 2.0. The desktop input and Android touch controls both drive the same game rules.

---

## Rendering support

- **Windows / Mac Catalyst**: Silk.NET native window with OpenGL 3.3 Core and `#version 330 core` shaders.
- **Android**: Native `GLSurfaceView` with OpenGL ES 2.0 and GLES-compatible shaders. The Android path intentionally does not depend on Silk.NET's mobile window backend.

---

## Project structure

```text
MauiSilkOpenGL/
├── LabyrinthGame.cs              # Shared procedural labyrinth model and rules
├── LabyrinthMesh.cs              # Shared labyrinth geometry builder
├── MainPage.xaml(.cs)            # Game launch, telemetry, and controls
├── OpenGL/
│   ├── SilkGlWindow.cs            # Desktop window, keyboard input, and lifecycle
│   ├── LabyrinthGlRenderer.cs     # Silk.NET labyrinth renderer
│   └── LabyrinthTextureLoader.cs  # Packaged maze texture loading
└── Platforms/Android/
    ├── OpenGlActivity.cs          # Android game HUD and touch controls
    └── LabyrinthGlesRenderer.cs   # OpenGL ES labyrinth renderer
```

---

## 📦 NuGet Package Dependencies

| Package | Version | Purpose |
|---|---|---|
| `Silk.NET.Windowing` | `2.23.0` | Native desktop window and event loop |
| `Silk.NET.Input` | `2.23.0` | Desktop keyboard input |
| `Silk.NET.OpenGL` | `2.23.0` | Strongly typed desktop OpenGL bindings |
| `Silk.NET.Maths` | `2.23.0` | High-performance vector and matrix primitives |
| `StbImageSharp` | `2.30.15` | Cross-platform decoding of packaged maze textures |
| `Microsoft.Maui.Controls` | `9.x` | .NET MAUI multi-platform application framework |

---

## 🛠️ Execution Instructions

### Running on Windows (WinUI 3 Desktop)
```powershell
# Build solution
dotnet build MauiSilkOpenGL.sln -f net11.0-windows10.0.19041.0

# Run project
dotnet run --project MauiSilkOpenGL\MauiSilkOpenGL.csproj -f net11.0-windows10.0.19041.0
```

### Running on macOS (Mac Catalyst Desktop)
```bash
dotnet run --project MauiSilkOpenGL/MauiSilkOpenGL.csproj -f net11.0-maccatalyst
```

### Running on Android (Emulator or Device)
In Visual Studio:
1. Select **`net11.0-android`** from the Framework dropdown.
2. Select an Android Emulator or your USB-connected device.
3. Press **F5** (or run from CLI: `dotnet build MauiSilkOpenGL\MauiSilkOpenGL.csproj -t:Run -f net11.0-android`).
