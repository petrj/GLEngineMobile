using System.Numerics;

namespace MauiSilkOpenGL;

public enum LabyrinthSoundEvent
{
    DiamondCollected,
    LastDiamondCollected,
    DoorClosed,
    LevelComplete,
    AlienHit,
    AlienAppeared,
    AlienDisappeared
}

public sealed class LabyrinthGame
{
    private const int MapSize = 41;
    private const float TileSize = 2.2f;
    private const float WalkSpeed = 2.4f;
    private const float AlienAppearDuration = 0.90f;
    private const float AlienDisappearDuration = 0.90f;
    private const float AlienTouchRadius = TileSize * 0.36f;
    private const float AlienMinSpawnDistance = TileSize * 1.9f;
    private const float AlienPreferredMaxDistance = TileSize * 8.0f;

    private enum AlienPhase
    {
        Hidden,
        Appearing,
        Visible,
        Disappearing
    }

    private readonly object _sync = new();
    private readonly Random _random = new();
    private bool[,] _openCells = new bool[MapSize, MapSize];
    private readonly HashSet<(int X, int Z)> _diamonds = new();
    private List<(int X, int Z)> _initialDiamonds = new();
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
    private AlienPhase _alienPhase = AlienPhase.Hidden;
    private float _alienTimer = 4.5f;
    private float _alienPhaseDuration = 4.5f;
    private Vector2 _alienPosition;
    private float _alienYaw;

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
            var alien = CreateAlienSnapshotCore();
            return new LabyrinthSnapshot(cells.ToArray(), _diamonds.ToArray(), _start, _exit, exitApproach, _diamonds.Count == 0, _position, _yaw, _revision, alien);
        }
    }

    public void Update(float deltaSeconds)
    {
        var dt = Math.Clamp(deltaSeconds, 0f, 0.25f);
        if (dt <= 0f)
            return;

        LabyrinthSoundEvent? soundEvent = null;
        lock (_sync)
        {
            _alienTimer -= dt;
            if (_alienPhase == AlienPhase.Hidden)
            {
                if (_alienTimer <= 0f)
                {
                    if (TrySpawnAlienCore())
                    {
                        _alienPhase = AlienPhase.Appearing;
                        _alienPhaseDuration = AlienAppearDuration;
                        _alienTimer = AlienAppearDuration;
                        soundEvent = LabyrinthSoundEvent.AlienAppeared;
                    }
                    else
                    {
                        _alienTimer = 2.0f;
                    }
                }
            }
            else if (_alienPhase == AlienPhase.Appearing)
            {
                UpdateAlienFacingCore();
                if (_alienTimer <= 0f)
                {
                    _alienPhase = AlienPhase.Visible;
                    _alienPhaseDuration = NextRange(4.5f, 7.5f);
                    _alienTimer = _alienPhaseDuration;
                }
            }
            else if (_alienPhase == AlienPhase.Visible)
            {
                UpdateAlienFacingCore();
                if (_alienTimer <= 0f)
                {
                    _alienPhase = AlienPhase.Disappearing;
                    _alienPhaseDuration = AlienDisappearDuration;
                    _alienTimer = AlienDisappearDuration;
                    soundEvent = LabyrinthSoundEvent.AlienDisappeared;
                }
            }
            else // Disappearing
            {
                UpdateAlienFacingCore();
                if (_alienTimer <= 0f)
                {
                    _alienPhase = AlienPhase.Hidden;
                    _alienPhaseDuration = NextRange(4.0f, 8.0f);
                    _alienTimer = _alienPhaseDuration;
                }
            }

            if (CheckAlienHitCore())
            {
                ResetCurrentLevelCore();
                soundEvent = LabyrinthSoundEvent.AlienHit;
            }
        }

        if (soundEvent.HasValue)
            SoundRequested?.Invoke(soundEvent.Value);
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

            if (CheckAlienHitCore())
            {
                ResetCurrentLevelCore();
                soundEvent = LabyrinthSoundEvent.AlienHit;
            }
            else
            {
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

        _initialDiamonds = _diamonds.ToList();
        _diamondGoal = _diamonds.Count;
        _collected = 0;
        _wasNearLockedExit = false;
        _position = CellToWorld(_start);
        _yaw = 0;
        ResetAlienCore(3.5f, 5.5f);
        _revision++;
    }

    private void ResetCurrentLevelCore()
    {
        _diamonds.Clear();
        foreach (var diamond in _initialDiamonds)
            _diamonds.Add(diamond);

        _diamondGoal = _diamonds.Count;
        _collected = 0;
        _wasNearLockedExit = false;
        _position = CellToWorld(_start);
        _yaw = 0;
        ResetAlienCore(4.5f, 6.5f);
        _revision++;
    }

    private void ResetAlienCore(float minDelay, float maxDelay)
    {
        _alienPhase = AlienPhase.Hidden;
        _alienPhaseDuration = NextRange(minDelay, maxDelay);
        _alienTimer = _alienPhaseDuration;
    }

    private bool TrySpawnAlienCore()
    {
        var preferred = new List<(int X, int Z)>();
        var preferredNoDiamond = new List<(int X, int Z)>();
        var fallback = new List<(int X, int Z)>();

        for (var x = 0; x < MapSize; x++)
        {
            for (var z = 0; z < MapSize; z++)
            {
                if (!_openCells[x, z])
                    continue;
                var cell = (x, z);
                if (cell == _start || cell == _exit)
                    continue;

                var dist = Vector2.Distance(_position, CellToWorld(cell));
                if (dist < AlienMinSpawnDistance)
                    continue;

                fallback.Add(cell);
                if (dist <= AlienPreferredMaxDistance)
                {
                    preferred.Add(cell);
                    if (!_diamonds.Contains(cell))
                        preferredNoDiamond.Add(cell);
                }
            }
        }

        var pool = preferredNoDiamond.Count > 0 ? preferredNoDiamond
            : preferred.Count > 0 ? preferred
            : fallback;
        if (pool.Count == 0)
            return false;

        var chosen = pool[_random.Next(pool.Count)];
        _alienPosition = CellToWorld(chosen);
        UpdateAlienFacingCore();
        return true;
    }

    private void UpdateAlienFacingCore()
    {
        var toPlayer = _position - _alienPosition;
        if (toPlayer.LengthSquared() > 1e-6f)
            _alienYaw = MathF.Atan2(toPlayer.X, toPlayer.Y);
    }

    private float GetAlienProgressCore() => _alienPhaseDuration > 0f
        ? Math.Clamp(1f - _alienTimer / _alienPhaseDuration, 0f, 1f)
        : 1f;

    private AlienSnapshot? CreateAlienSnapshotCore()
    {
        if (_alienPhase == AlienPhase.Hidden)
            return null;

        if (_alienPhase == AlienPhase.Visible)
            return new AlienSnapshot(_alienPosition, _alienYaw, 1f, 1f, 0f, 1f, 0f, 1f, false);

        var p = GetAlienProgressCore();
        if (_alienPhase == AlienPhase.Appearing)
        {
            var inv = 1f - p;
            var easeOut = 1f - inv * inv * inv;
            var scaleXZ = 0.25f + 0.75f * easeOut;
            var scaleY = 1.55f - 0.55f * easeOut;
            var heightOffset = (1f - easeOut) * 0.14f;
            var alpha = Math.Clamp(p * 1.25f, 0f, 1f);
            var beam = MathF.Sin(p * MathF.PI);
            return new AlienSnapshot(_alienPosition, _alienYaw, scaleXZ, scaleY, heightOffset, alpha, beam, p, true);
        }

        // Disappearing: stretch upward into a thin fading beam
        var easeIn = p * p;
        var outScaleXZ = 1f - 0.88f * easeIn;
        var outScaleY = 1f + 0.85f * easeIn;
        var outHeightOffset = easeIn * 0.35f;
        var outAlpha = Math.Clamp(1f - p * 1.15f, 0f, 1f);
        var outBeam = MathF.Sin(p * MathF.PI);
        return new AlienSnapshot(_alienPosition, _alienYaw, outScaleXZ, outScaleY, outHeightOffset, outAlpha, outBeam, p, false);
    }

    private bool CheckAlienHitCore()
    {
        if (_alienPhase == AlienPhase.Hidden || _alienPhase == AlienPhase.Disappearing)
            return false;
        if (_alienPhase == AlienPhase.Appearing && GetAlienProgressCore() < 0.70f)
            return false;
        return Vector2.Distance(_position, _alienPosition) < AlienTouchRadius;
    }

    private float NextRange(float min, float max) => min + (float)_random.NextDouble() * (max - min);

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

public sealed record AlienSnapshot(
    Vector2 Position,
    float Yaw,
    float ScaleXZ,
    float ScaleY,
    float HeightOffset,
    float Alpha,
    float BeamIntensity,
    float EffectProgress,
    bool IsAppearing);

public sealed record LabyrinthSnapshot(
    (int X, int Z)[] OpenCells,
    (int X, int Z)[] Diamonds,
    (int X, int Z) StartCell,
    (int X, int Z) ExitCell,
    (int X, int Z) ExitApproach,
    bool ExitUnlocked,
    Vector2 Position,
    float Yaw,
    int Revision,
    AlienSnapshot? Alien);
