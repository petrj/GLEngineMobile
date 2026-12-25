using System.Diagnostics;
using System.Numerics;

namespace MauiSilkOpenGL;

public enum GameSceneMode
{
    Labyrinth,
    SpaceDemo
}

public sealed class SpaceDemoModel
{
    private readonly object _sync = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private float _yaw = 180f;
    private float _pitch;
    private float _distance = 24f;

    public SpaceDemoSnapshot CreateSnapshot()
    {
        lock (_sync)
            return new SpaceDemoSnapshot((float)_clock.Elapsed.TotalSeconds, _yaw, _pitch, _distance);
    }

    public void Rotate(float horizontal, float vertical)
    {
        lock (_sync)
        {
            _yaw = (_yaw + horizontal) % 360f;
            _pitch = Math.Clamp(_pitch + vertical, -75f, 75f);
        }
    }

    public void Zoom(float amount)
    {
        lock (_sync)
            _distance = Math.Clamp(_distance + amount, 10f, 60f);
    }
}

public readonly record struct SpaceDemoSnapshot(float Time, float Yaw, float Pitch, float Distance);
