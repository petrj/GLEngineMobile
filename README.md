# GL Engine Demos - .NET MAUI and OpenGL

This MAUI app hosts two migrated Xamarin/OpenTK scenes: **Easy 3D Labyrinth** and **SpaceDemo**. The labyrinth is a first-person, procedurally generated corridor maze: collect its diamonds to unlock the exit, then find the exit to advance to a harder level. SpaceDemo displays a rotating Earth and Moon, an orbiting Enterprise, a Borg cube, and a star field. Its Enterprise mesh is triangulated from the legacy `enterprise.xml` export into `Resources/Raw/SpaceTextures/enterprise.mesh` and shared by the desktop and Android renderers. Regenerate the mesh after editing the XML with `pwsh -File Tools/ConvertEnterpriseXml.ps1`.

## Gameplay and controls

- Choose either scene on the MAUI page. On desktop, launch the native Silk.NET window; in SpaceDemo use **W/S** or up/down to tilt, **A/D** or left/right to orbit the view, and **Q/E** to zoom. In the labyrinth, **W/S** moves, **A/D** or left/right turns, and **Q/E** strafes. The on-page and Android turn buttons follow the same left/right direction.
- Android uses a native OpenGL ES surface and scene-specific on-screen controls. SpaceDemo also supports one-finger drag to look and pinch to zoom. Use Back or Close to return.
- Labyrinth level length and diamond count increase with progression. Movement is constrained to generated corridor cells, collectibles update the mesh, and the exit changes appearance when unlocked.
- The labyrinth uses the original Xamarin image textures for its floors, ceilings, walls, special start/exit tiles, and diamonds. SpaceDemo uses the original Earth, Moon, Enterprise, and Borg textures; its orbital geometry and star field are generated in code.

## Architecture

`LabyrinthGame` owns the platform-neutral maze, movement, collision, collection, and level rules. It exposes consistent snapshots for rendering. `LabyrinthMesh` groups textured floors, ceilings, walls, and diamonds into material batches while keeping the exit frame colored. `LabyrinthTextureLoader` reads the packaged original images and decodes them for both renderers.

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
├── SpaceDemoModel.cs             # Scene choice and orbit camera state
├── MainPage.xaml(.cs)            # Scene picker, launch, telemetry, and controls
├── OpenGL/
│   ├── SilkGlWindow.cs            # Desktop window, keyboard input, and lifecycle
│   ├── LabyrinthGlRenderer.cs     # Silk.NET labyrinth renderer
│   ├── LabyrinthTextureLoader.cs  # Packaged maze texture loading
│   └── SpaceDemoGlRenderer.cs     # Silk.NET space scene renderer
└── Platforms/Android/
    ├── OpenGlActivity.cs          # Android scene HUD and touch controls
    ├── LabyrinthGlesRenderer.cs   # OpenGL ES labyrinth renderer
    └── SpaceDemoGlesRenderer.cs   # OpenGL ES space scene renderer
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
