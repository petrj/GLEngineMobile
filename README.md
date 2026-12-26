# Eeasy 3D Labyrinth

**Eeasy 3D Labyrinth** is a 3D game for Android and Windows, built with .NET MAUI and OpenGL. Explore procedurally generated corridors, collect diamonds to unlock the exit, and use its oval teleport pad to progress through harder levels.

## Screenshots

| Explore the labyrinth | Unlock the exit | Collect diamonds |
|:---:|:---:|:---:|
| ![A gray alien in a metallic labyrinth corridor](www/Screenshots/maze-corridor.png) | ![The glowing teleport pad after the exit is unlocked](www/Screenshots/maze-exit-unlocked.png) | ![A red diamond waiting in a futuristic corridor](www/Screenshots/collect-a-diamond.png) |

| Watch for aliens | Explore a wider chamber | Progress through levels |
|:---:|:---:|:---:|
| ![An alien stands in a narrow labyrinth corridor](www/Screenshots/level-seven-alien.png) | ![A drone, alien, and diamond in a wide metallic chamber](www/Screenshots/alien-chamber.png) | ![A view down a metallic corridor during level four](www/Screenshots/level-four-progress.png) |

## Gameplay and controls

- On Windows, launch the native Silk.NET window. **W/S** moves, **A/D** or left/right turns, and **Q/E** strafes. The on-page and Android turn buttons follow the same left/right direction.
- Android uses a native OpenGL ES surface with on-screen movement controls. Use Back or Close to return.
- Labyrinth level length and diamond count increase with progression. Movement is constrained to generated corridor cells, collectibles update the mesh, and the exit becomes a compact oval floor pad when unlocked. On arrival at the start of a game, a new level, or after an alien hit, the 3D teleport beam starts with its sound over a black screen that fades into the level; movement stays locked until the effect finishes. If an alien touches the player, a departure beam and fade-out begin while movement is locked and the hit sound plays; afterward, the player returns to the level start. Stepping onto the exit locks movement and plays the level-complete sound; after it finishes, the alien-disappearance sound and departure beam fade the scene to black before the next level.
- The labyrinth uses the original Xamarin image textures for its floors, ceilings, walls, special start/exit tiles, and diamonds.

## Architecture

`LabyrinthGame` owns the platform-neutral maze, movement, collision, collection, and level rules. It exposes consistent snapshots for rendering. `LabyrinthMesh` groups textured floors, ceilings, walls, and diamonds into material batches while building the exit pad from colored geometry. `LabyrinthTextureLoader` reads the packaged original images and decodes them for both renderers.

On Windows and Mac Catalyst, `SilkGlWindow` runs its Silk.NET event loop and OpenGL renderer on a dedicated thread, keeping MAUI responsive. On Android, a native `GLSurfaceView` renders the same game model with OpenGL ES 2.0. The desktop input and Android touch controls both drive the same game rules.

---

## Rendering support

- **Windows / Mac Catalyst**: Silk.NET native window with OpenGL 3.3 Core and `#version 330 core` shaders.
- **Android**: Native `GLSurfaceView` with OpenGL ES 2.0 and GLES-compatible shaders. The Android path intentionally does not depend on Silk.NET's mobile window backend.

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
