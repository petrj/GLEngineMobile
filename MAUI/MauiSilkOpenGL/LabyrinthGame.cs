using System.Numerics;

namespace MauiSilkOpenGL;

public enum LabyrinthSoundEvent
{
    DiamondCollected,
    LastDiamondCollected,
    DoorClosed,
    LevelComplete
}

public sealed class LabyrinthGame
{
    private const int MapSize = 41;
    private const float TileSize = 2.2f;
    private const float WalkSpeed = 2.4f;
    private readonly object _sync = new();
    private readonly Random _random = new();
    private bool[,] _openCells = new bool[MapSize, MapSize];
    private readonly HashSet<(int X, int Z)> _diamonds = new();
    private List<(int X, int Z)> _path = new();
    private (int X, int Z) _start;
    private (int X, int Z) _exit;
    private Vector2 _position;
    private float _yaw;
    private int _level = 1;
    private int _collected;
    private int _diamondGoal;
    private int _revision;
    private bool _wasNearLockedExit;

    public event Action<LabyrinthSoundEvent>? SoundRequested;

    public int Level { get { lock (_sync) return _level; } }
    public int Collected { get { lock (_sync) return _collected; } }
    public int DiamondGoal { get { lock (_sync) return _diamondGoal; } }
    public int RemainingDiamonds { get { lock (_sync) return _diamonds.Count; } }
    public bool ExitUnlocked { get { lock (_sync) return _diamonds.Count == 0; } }
    public int Revision { get { lock (_sync) return _revision; } }
    public Vector2 Position { get { lock (_sync) return _position; } }
    public float Yaw { get { lock (_sync) return _yaw; } }
    public (int X, int Z) ExitCell { get { lock (_sync) return _exit; } }
    public string Objective => ExitUnlocked ? "Find the exit" : "Collect every diamond to unlock the exit";

    public LabyrinthGame()
    {
        GenerateLevel();
    }

    public bool IsOpen(int x, int z)
    {
        lock (_sync)
            return x >= 0 && z >= 0 && x < MapSize && z < MapSize && _openCells[x, z];
    }

    public (int X, int Z)[] GetOpenCells()
    {
        lock (_sync)
        {
            var cells = new List<(int X, int Z)>();
            for (var x = 0; x < MapSize; x++)
                for (var z = 0; z < MapSize; z++)
                    if (_openCells[x, z])
                        cells.Add((x, z));
            return cells.ToArray();
        }
    }

    public LabyrinthSnapshot CreateSnapshot()
    {
        lock (_sync)
        {
            var cells = new List<(int X, int Z)>();
            for (var x = 0; x < MapSize; x++)
                for (var z = 0; z < MapSize; z++)
                    if (_openCells[x, z])
                        cells.Add((x, z));

            var previous = _path[^2];
            var exitApproach = (_exit.X - previous.X, _exit.Z - previous.Z);
            return new LabyrinthSnapshot(cells.ToArray(), _diamonds.ToArray(), _start, _exit, exitApproach, _diamonds.Count == 0, _position, _yaw, _revision);
        }
    }

    public void MoveForward(float amount)
    {
        lock (_sync)
        {
            var yaw = DegreesToRadians(_yaw);
            TryMove(new Vector2(MathF.Sin(yaw), MathF.Cos(yaw)) * amount * WalkSpeed);
        }
    }

    public void MoveSideways(float amount)
    {
        lock (_sync)
        {
            var yaw = DegreesToRadians(_yaw);
            TryMove(new Vector2(MathF.Cos(yaw), -MathF.Sin(yaw)) * amount * WalkSpeed);
        }
    }

    public void Rotate(float degrees)
    {
        lock (_sync)
            _yaw = (_yaw + degrees) % 360f;
    }

    public void Restart()
    {
        lock (_sync)
        {
            _level = 1;
            GenerateLevel();
        }
    }

    public bool IsNearExit()
    {
        lock (_sync)
        {
            var exitPosition = CellToWorld(_exit);
            return Vector2.Distance(_position, exitPosition) < TileSize * 0.48f;
        }
    }

    private void TryMove(Vector2 delta)
    {
        LabyrinthSoundEvent? soundEvent = null;
        var levelCompleted = false;

        lock (_sync)
        {
            var candidate = _position + delta;
            var cellX = (int)MathF.Round(candidate.X / TileSize);
            var cellZ = (int)MathF.Round(candidate.Y / TileSize);
            if (cellX >= 0 && cellZ >= 0 && cellX < MapSize && cellZ < MapSize && _openCells[cellX, cellZ])
                _position = candidate;

            var collected = _diamonds.RemoveWhere(cell => Vector2.Distance(_position, CellToWorld(cell)) < TileSize * 0.38f);
            if (collected > 0)
            {
                _collected += collected;
                _revision++;
                soundEvent = _diamonds.Count == 0
                    ? LabyrinthSoundEvent.LastDiamondCollected
                    : LabyrinthSoundEvent.DiamondCollected;
            }

            var nearExit = IsNearExitCore();
            var nearLockedExit = _diamonds.Count > 0 && nearExit;
            if (nearLockedExit && !_wasNearLockedExit && soundEvent == null)
                soundEvent = LabyrinthSoundEvent.DoorClosed;
            _wasNearLockedExit = nearLockedExit;

            if (_diamonds.Count == 0 && nearExit)
            {
                _level++;
                GenerateLevel();
                levelCompleted = true;
            }
        }

        if (soundEvent.HasValue)
            SoundRequested?.Invoke(soundEvent.Value);
        if (levelCompleted)
            SoundRequested?.Invoke(LabyrinthSoundEvent.LevelComplete);
    }

    private bool IsNearExitCore()
    {
        var exitPosition = CellToWorld(_exit);
        return Vector2.Distance(_position, exitPosition) < TileSize * 0.48f;
    }

    private void GenerateLevel()
    {
        var moves = _level <= 5 ? _level * 5 : _level <= 20 ? 20 + _level : 40;
        _diamondGoal = _level <= 5 ? _level * 2 : _level <= 20 ? 5 + _level : 25;
        _openCells = new bool[MapSize, MapSize];
        _diamonds.Clear();
        _path = CreatePath(moves, _diamondGoal + 3);
        _start = _path[0];
        _exit = _path[^1];
        foreach (var cell in _path)
            _openCells[cell.X, cell.Z] = true;

        var candidates = GetReachableDiamondCandidates();
        Shuffle(candidates);
        var count = Math.Min(_diamondGoal, candidates.Count);
        for (var i = 0; i < count; i++)
            _diamonds.Add(candidates[i]);

        _diamondGoal = _diamonds.Count;
        _collected = 0;
        _wasNearLockedExit = false;
        _position = CellToWorld(_start);
        _yaw = 0;
        _revision++;
    }

    private List<(int X, int Z)> GetReachableDiamondCandidates()
    {
        var visited = new HashSet<(int X, int Z)> { _start };
        var queue = new Queue<(int X, int Z)>();
        var candidates = new List<(int X, int Z)>();
        queue.Enqueue(_start);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current != _start && current != _exit)
                candidates.Add(current);

            for (var direction = 0; direction < 4; direction++)
            {
                var next = NextCell(current, direction);
                if (next.X < 0 || next.Z < 0 || next.X >= MapSize || next.Z >= MapSize)
                    continue;
                if (!_openCells[next.X, next.Z] || !visited.Add(next))
                    continue;
                queue.Enqueue(next);
            }
        }

        return candidates;
    }

    private void Shuffle<T>(List<T> items)
    {
        for (var i = items.Count - 1; i > 0; i--)
        {
            var j = _random.Next(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private List<(int X, int Z)> CreatePath(int moves, int minimumCells)
    {
        const int center = MapSize / 2;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var path = new List<(int X, int Z)> { (center, center) };
            var visited = new HashSet<(int X, int Z)> { (center, center) };
            var current = (X: center, Z: center);
            var direction = 0;

            for (var move = 0; move <= moves; move++)
            {
                var steps = move == 0 ? 4 : _random.Next(1, 4);
                for (var step = 0; step < steps; step++)
                {
                    var options = new[] { direction, _random.Next(4), _random.Next(4), _random.Next(4) };
                    var next = default((int X, int Z));
                    var found = false;
                    foreach (var option in options)
                    {
                        var candidate = NextCell(current, option);
                        if (candidate.X <= 1 || candidate.Z <= 1 || candidate.X >= MapSize - 2 || candidate.Z >= MapSize - 2 || visited.Contains(candidate))
                            continue;
                        next = candidate;
                        direction = option;
                        found = true;
                        break;
                    }

                    if (!found)
                        break;

                    current = next;
                    path.Add(current);
                    visited.Add(current);
                }

                direction = _random.Next(4);
            }

            if (path.Count >= minimumCells)
                return path;
        }

        var fallback = new List<(int X, int Z)> { (center, center) };
        var z = center;
        var fallbackDirection = 1;
        var x = center;
        while (fallback.Count < minimumCells)
        {
            var nextZ = z + fallbackDirection;
            if (nextZ <= 1 || nextZ >= MapSize - 2)
            {
                x++;
                if (x >= MapSize - 2)
                    break;
                fallback.Add((x, z));
                fallbackDirection *= -1;
                continue;
            }

            z = nextZ;
            fallback.Add((x, z));
        }
        return fallback;
    }

    private static (int X, int Z) NextCell((int X, int Z) cell, int direction) => direction switch
    {
        0 => (cell.X, cell.Z + 1),
        1 => (cell.X + 1, cell.Z),
        2 => (cell.X, cell.Z - 1),
        _ => (cell.X - 1, cell.Z)
    };

    private static Vector2 CellToWorld((int X, int Z) cell) => new(cell.X * TileSize, cell.Z * TileSize);
    private static float DegreesToRadians(float degrees) => degrees * (MathF.PI / 180f);
}

public sealed record LabyrinthSnapshot(
    (int X, int Z)[] OpenCells,
    (int X, int Z)[] Diamonds,
    (int X, int Z) StartCell,
    (int X, int Z) ExitCell,
    (int X, int Z) ExitApproach,
    bool ExitUnlocked,
    Vector2 Position,
    float Yaw,
    int Revision);
