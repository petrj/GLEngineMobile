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

public enum AlienColor
{
    Gray,
    Green,
    Violet
}

public enum DiamondColor
{
    Blue,
    Green,
    Red,
    Gold,
    Violet,
    Cyan,
    Magenta
}

public sealed class LabyrinthGame
{
    private const int MapSize = 41;
    private const float TileSize = 2.2f;
    private const float PlayerRadius = 0.32f;
    private const float WalkSpeed = 2.4f;
    private const float TeleportDuration = 0.90f;
    private const float AlienAppearDuration = TeleportDuration;
    private const float AlienDisappearDuration = TeleportDuration;
    private const float AlienTouchRadius = TileSize * 0.36f;
    private const float AlienMinSpawnDistance = TileSize * 1.9f;
    private const float AlienNearMaxDistance = TileSize * 7.5f;
    private const float AlienMidMaxDistance = TileSize * 12.0f;
    private const float AlienMinSpacing = TileSize * 1.6f;
    private const float AlienSoundHearDistance = TileSize * 11.0f;
    private const float AlienSoundCooldownSeconds = 0.65f;
    private const int AlienCellsPerExtraSlot = 9;
    private const int MaxAliens = 14;
    private const int MechanicSpiderCount = 3;
    private const float MechanicSpiderHighHeight = 2.35f;
    private const float MechanicSpiderLowHeight = 1.10f;
    private const float MechanicSpiderTouchHeight = 1.45f;
    private const float MechanicSpiderTouchRadius = TileSize * 0.36f;
    private const float MechanicSpiderMinSpacing = TileSize;

    private enum AlienPhase
    {
        Hidden,
        Appearing,
        Visible,
        Disappearing
    }

    private enum MechanicSpiderPhase
    {
        Hidden,
        Descending,
        Resting,
        Ascending
    }

    private sealed class AlienEntity
    {
        public AlienPhase Phase = AlienPhase.Hidden;
        public float Timer;
        public float PhaseDuration;
        public Vector2 Position;
        public float Yaw;
        public AlienColor Color = AlienColor.Gray;
        public float LeftArmAngle;
        public float RightArmAngle;
        public float LeftArmTarget;
        public float RightArmTarget;
        public float LeftArmTimer;
        public float RightArmTimer;
    }

    private sealed class MechanicSpiderEntity
    {
        public MechanicSpiderPhase Phase = MechanicSpiderPhase.Hidden;
        public float Timer;
        public float PhaseDuration;
        public Vector2 Position;
        public float Height = MechanicSpiderHighHeight;
        public float Yaw;
        public float RestingStartYaw;
    }

    private readonly object _sync = new();
    private readonly Random _random = new();
    private bool[,] _openCells = new bool[MapSize, MapSize];
    private readonly HashSet<(int X, int Z)> _diamonds = new();
    private List<(int X, int Z)> _initialDiamonds = new();
    private List<(int X, int Z)> _path = new();
    private readonly List<AlienEntity> _aliens = new();
    private readonly List<MechanicSpiderEntity> _mechanicSpiders = new();
    private float _alienSoundCooldown;
    private (int X, int Z) _start;
    private (int X, int Z) _exit;
    private Vector2 _position;
    private float _yaw;
    private int _level = 1;
    private int _collected;
    private int _diamondGoal;
    private DiamondColor _diamondColor = DiamondColor.Blue;
    private int _revision;
    private bool _wasNearLockedExit;
    private bool _levelTransferPending;
    private bool _exitSoundFinished;
    private bool _levelTransferActive;
    private float _levelTransferTimer;
    private bool _levelArrivalPending;
    private bool _levelArrivalActive;
    private float _levelArrivalTimer;
    private bool _alienHitPending;
    private bool _alienHitSoundFinished;
    private float _alienHitFadeTimer;

    public event Action<LabyrinthSoundEvent>? SoundRequested;
    public event Action<int>? LevelCompleted;

    public void NotifySoundPlaybackFinished(LabyrinthSoundEvent soundEvent)
    {
        if (soundEvent != LabyrinthSoundEvent.LevelComplete && soundEvent != LabyrinthSoundEvent.AlienHit)
            return;

        lock (_sync)
        {
            if (soundEvent == LabyrinthSoundEvent.LevelComplete && _levelTransferPending)
                _exitSoundFinished = true;
            else if (soundEvent == LabyrinthSoundEvent.AlienHit && _alienHitPending)
                _alienHitSoundFinished = true;
        }
    }

    public int Level { get { lock (_sync) return _level; } }
    public int Collected { get { lock (_sync) return _collected; } }
    public int DiamondGoal { get { lock (_sync) return _diamondGoal; } }
    public int RemainingDiamonds { get { lock (_sync) return _diamonds.Count; } }
    public bool ExitUnlocked { get { lock (_sync) return _diamonds.Count == 0; } }
    public int Revision { get { lock (_sync) return _revision; } }
    public Vector2 Position { get { lock (_sync) return _position; } }
    public float Yaw { get { lock (_sync) return _yaw; } }
    public (int X, int Z) ExitCell { get { lock (_sync) return _exit; } }
    public string Objective => ExitUnlocked
        ? LocalizationManager.GetString("FindExit")
        : LocalizationManager.GetString("CollectEveryDiamond");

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
            var aliens = CreateAlienSnapshotsCore();
            var transferProgress = _levelTransferActive
                ? 1f - _levelTransferTimer / TeleportDuration
                : 0f;
            var arrivalProgress = _levelArrivalActive
                ? 1f - _levelArrivalTimer / TeleportDuration
                : 0f;
            var alienHitProgress = _alienHitPending
                ? 1f - _alienHitFadeTimer / TeleportDuration
                : 0f;
            var mechanicSpiders = CreateMechanicSpiderSnapshotsCore();
            return new LabyrinthSnapshot(cells.ToArray(), _diamonds.ToArray(), _start, _exit, exitApproach, _diamonds.Count == 0,
                _levelTransferActive, transferProgress, _alienHitPending, alienHitProgress,
                _levelArrivalActive, arrivalProgress,
                _position, _yaw, _revision, aliens, mechanicSpiders, _diamondColor);
        }
    }

    public void Update(float deltaSeconds)
    {
        var dt = Math.Clamp(deltaSeconds, 0f, 0.25f);
        if (dt <= 0f)
            return;

        LabyrinthSoundEvent? soundEvent = null;
        int? completedLevel = null;
        var bestSoundDistance = float.PositiveInfinity;
        lock (_sync)
        {
            if (_alienSoundCooldown > 0f)
                _alienSoundCooldown = Math.Max(0f, _alienSoundCooldown - dt);

            if (_alienHitPending)
            {
                _alienHitFadeTimer = Math.Max(0f, _alienHitFadeTimer - dt);
                if (_alienHitSoundFinished)
                {
                    _alienHitPending = false;
                    _alienHitSoundFinished = false;
                    _alienHitFadeTimer = 0f;
                    ResetCurrentLevelCore();
                    _levelArrivalActive = true;
                    _levelArrivalTimer = TeleportDuration;
                    soundEvent = LabyrinthSoundEvent.AlienAppeared;
                }
            }
            else if (_levelArrivalPending)
            {
                _levelArrivalPending = false;
                _levelArrivalActive = true;
                _levelArrivalTimer = TeleportDuration;
                soundEvent = LabyrinthSoundEvent.AlienAppeared;
            }
            else if (_levelArrivalActive)
            {
                _levelArrivalTimer = Math.Max(0f, _levelArrivalTimer - dt);
                if (_levelArrivalTimer <= 0f)
                    _levelArrivalActive = false;
            }
            else if (_levelTransferPending)
            {
                if (_exitSoundFinished)
                {
                    _levelTransferPending = false;
                    _exitSoundFinished = false;
                    _levelTransferActive = true;
                    _levelTransferTimer = TeleportDuration;
                    soundEvent = LabyrinthSoundEvent.AlienDisappeared;
                }
            }
            else if (_levelTransferActive)
            {
                _levelTransferTimer = Math.Max(0f, _levelTransferTimer - dt);
                if (_levelTransferTimer <= 0f)
                {
                    _levelTransferActive = false;
                    _level++;
                    GenerateLevel();
                    _levelArrivalActive = true;
                    _levelArrivalTimer = TeleportDuration;
                    soundEvent = LabyrinthSoundEvent.AlienAppeared;
                    completedLevel = _level;
                }
            }
            else
            {
                for (var i = 0; i < _aliens.Count; i++)
                {
                    var alien = _aliens[i];
                    alien.Timer -= dt;
                    if (alien.Phase == AlienPhase.Hidden)
                    {
                        if (alien.Timer <= 0f)
                        {
                            var preferNear = i == 0 || !HasActiveAlienNearPlayerCore(AlienNearMaxDistance * 1.15f);
                            if (TrySpawnAlienCore(alien, preferNear))
                            {
                                alien.Phase = AlienPhase.Appearing;
                                alien.PhaseDuration = AlienAppearDuration;
                                alien.Timer = AlienAppearDuration;
                                ConsiderTeleportSoundCore(alien, LabyrinthSoundEvent.AlienAppeared, ref soundEvent, ref bestSoundDistance);
                            }
                            else
                            {
                                alien.Timer = NextRange(1.5f, 3.0f);
                            }
                        }
                    }
                    else if (alien.Phase == AlienPhase.Appearing)
                    {
                        UpdateAlienFacingCore(alien);
                        UpdateAlienArmsCore(alien, dt);
                        if (alien.Timer <= 0f)
                        {
                            alien.Phase = AlienPhase.Visible;
                            alien.PhaseDuration = NextRange(4.5f, 7.5f);
                            alien.Timer = alien.PhaseDuration;
                        }
                    }
                    else if (alien.Phase == AlienPhase.Visible)
                    {
                        UpdateAlienFacingCore(alien);
                        UpdateAlienArmsCore(alien, dt);
                        if (alien.Timer <= 0f)
                        {
                            alien.Phase = AlienPhase.Disappearing;
                            alien.PhaseDuration = AlienDisappearDuration;
                            alien.Timer = AlienDisappearDuration;
                            ConsiderTeleportSoundCore(alien, LabyrinthSoundEvent.AlienDisappeared, ref soundEvent, ref bestSoundDistance);
                        }
                    }
                    else // Disappearing
                    {
                        UpdateAlienFacingCore(alien);
                        UpdateAlienArmsCore(alien, dt);
                        if (alien.Timer <= 0f)
                        {
                            alien.Phase = AlienPhase.Hidden;
                            // Slightly shorter hidden window when there's only 1 alien; staggered comfortably for larger squads
                            var maxHidden = _aliens.Count == 1 ? 7.0f : 8.5f + Math.Min(_aliens.Count, 4) * 0.6f;
                            alien.PhaseDuration = NextRange(3.2f, maxHidden);
                            alien.Timer = alien.PhaseDuration;
                        }
                    }
                }

                UpdateMechanicSpidersCore(dt);

                if (CheckEnemyHitCore())
                {
                    _alienHitPending = true;
                    _alienHitSoundFinished = false;
                    _alienHitFadeTimer = TeleportDuration;
                    soundEvent = LabyrinthSoundEvent.AlienHit;
                }
                else if (soundEvent.HasValue)
                {
                    _alienSoundCooldown = AlienSoundCooldownSeconds;
                }
            }
        }

        if (completedLevel.HasValue)
            LevelCompleted?.Invoke(completedLevel.Value);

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
        {
            if (!_levelTransferPending && !_levelTransferActive &&
                !_levelArrivalPending && !_levelArrivalActive && !_alienHitPending)
                _yaw = (_yaw + degrees) % 360f;
        }
    }

    public void Restart()
        => StartAtLevel(1);

    public void StartAtLevel(int level)
    {
        lock (_sync)
        {
            _level = Math.Max(1, level);
            GenerateLevel();
            _levelArrivalPending = true;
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

        lock (_sync)
        {
            if (_levelTransferPending || _levelTransferActive ||
                _levelArrivalPending || _levelArrivalActive || _alienHitPending)
                return;

            var candidateX = new Vector2(_position.X + delta.X, _position.Y);
            if (CanOccupyCore(candidateX))
                _position = candidateX;

            var candidateZ = new Vector2(_position.X, _position.Y + delta.Y);
            if (CanOccupyCore(candidateZ))
                _position = candidateZ;

            if (CheckEnemyHitCore())
            {
                _alienHitPending = true;
                _alienHitSoundFinished = false;
                _alienHitFadeTimer = TeleportDuration;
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
                    _levelTransferPending = true;
                    _exitSoundFinished = false;
                    soundEvent = LabyrinthSoundEvent.LevelComplete;
                }
            }
        }

        if (soundEvent.HasValue)
            SoundRequested?.Invoke(soundEvent.Value);
    }

    private bool CanOccupyCore(Vector2 pos)
    {
        var minX = (int)MathF.Floor((pos.X - PlayerRadius) / TileSize + 0.5f);
        var maxX = (int)MathF.Floor((pos.X + PlayerRadius) / TileSize + 0.5f);
        var minZ = (int)MathF.Floor((pos.Y - PlayerRadius) / TileSize + 0.5f);
        var maxZ = (int)MathF.Floor((pos.Y + PlayerRadius) / TileSize + 0.5f);

        for (var x = minX; x <= maxX; x++)
        {
            for (var z = minZ; z <= maxZ; z++)
            {
                if (x < 0 || z < 0 || x >= MapSize || z >= MapSize || !_openCells[x, z])
                    return false;
            }
        }

        return true;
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
        _diamondColor = PickDiamondColorForLevel();
        _collected = 0;
        _wasNearLockedExit = false;
        _levelTransferPending = false;
        _exitSoundFinished = false;
        _levelTransferActive = false;
        _levelTransferTimer = 0f;
        _levelArrivalPending = false;
        _levelArrivalActive = false;
        _levelArrivalTimer = 0f;
        _alienHitPending = false;
        _alienHitSoundFinished = false;
        _alienHitFadeTimer = 0f;
        _position = CellToWorld(_start);
        _yaw = 0;
        ConfigureAliensForLevelCore(3.5f, 5.2f);
        ResetMechanicSpidersCore(5f, 8f);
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
        ResetAliensCore(4.5f, 6.2f);
        ResetMechanicSpidersCore(4f, 7f);
        _revision++;
    }

    private void ConfigureAliensForLevelCore(float firstMinDelay, float firstMaxDelay)
    {
        var openCellCount = 0;
        for (var x = 0; x < MapSize; x++)
            for (var z = 0; z < MapSize; z++)
                if (_openCells[x, z])
                    openCellCount++;

        var alienCount = Math.Clamp(1 + openCellCount / AlienCellsPerExtraSlot, 2, MaxAliens);
        _aliens.Clear();
        for (var i = 0; i < alienCount; i++)
            _aliens.Add(new AlienEntity());

        ResetAliensCore(firstMinDelay, firstMaxDelay);
    }

    private void ResetAliensCore(float firstMinDelay, float firstMaxDelay)
    {
        _alienSoundCooldown = 0f;
        for (var i = 0; i < _aliens.Count; i++)
        {
            var alien = _aliens[i];
            alien.Phase = AlienPhase.Hidden;
            var stagger = Math.Min(i * 1.1f, 12.0f);
            var delay = NextRange(firstMinDelay + stagger, firstMaxDelay + stagger);
            alien.PhaseDuration = delay;
            alien.Timer = delay;
        }
    }

    private void ResetMechanicSpidersCore(float firstMinDelay, float firstMaxDelay)
    {
        while (_mechanicSpiders.Count < MechanicSpiderCount)
            _mechanicSpiders.Add(new MechanicSpiderEntity());
        while (_mechanicSpiders.Count > MechanicSpiderCount)
            _mechanicSpiders.RemoveAt(_mechanicSpiders.Count - 1);

        for (var index = 0; index < _mechanicSpiders.Count; index++)
        {
            var spider = _mechanicSpiders[index];
            spider.Phase = MechanicSpiderPhase.Hidden;
            spider.PhaseDuration = NextRange(firstMinDelay + index * 3f, firstMaxDelay + index * 3f);
            spider.Timer = spider.PhaseDuration;
            spider.Height = MechanicSpiderHighHeight;
        }
    }

    private void UpdateMechanicSpidersCore(float dt)
    {
        foreach (var spider in _mechanicSpiders)
            UpdateMechanicSpiderCore(spider, dt);
    }

    private void UpdateMechanicSpiderCore(MechanicSpiderEntity spider, float dt)
    {
        spider.Timer -= dt;

        switch (spider.Phase)
        {
            case MechanicSpiderPhase.Hidden:
                if (spider.Timer <= 0f)
                {
                    if (TrySpawnMechanicSpiderCore(spider))
                    {
                        spider.Phase = MechanicSpiderPhase.Descending;
                        spider.PhaseDuration = 1.15f;
                        spider.Timer = spider.PhaseDuration;
                        spider.Height = MechanicSpiderHighHeight;
                    }
                    else
                    {
                        spider.Timer = NextRange(3f, 5f);
                    }
                }
                break;

            case MechanicSpiderPhase.Descending:
                var descendProgress = GetMechanicSpiderProgressCore(spider);
                var descendEase = descendProgress * descendProgress * (3f - 2f * descendProgress);
                spider.Height = MechanicSpiderHighHeight +
                    (MechanicSpiderLowHeight - MechanicSpiderHighHeight) * descendEase;
                if (spider.Timer <= 0f)
                {
                    spider.Phase = MechanicSpiderPhase.Resting;
                    spider.PhaseDuration = NextRange(2.5f, 4f);
                    spider.Timer = spider.PhaseDuration;
                    spider.Height = MechanicSpiderLowHeight;
                    spider.RestingStartYaw = spider.Yaw;
                }
                break;

            case MechanicSpiderPhase.Resting:
                spider.Height = MechanicSpiderLowHeight;
                var turnProgress = GetMechanicSpiderProgressCore(spider);
                var turnEase = turnProgress * turnProgress * (3f - 2f * turnProgress);
                spider.Yaw = spider.RestingStartYaw + MathF.PI * turnEase;
                if (spider.Timer <= 0f)
                {
                    spider.Phase = MechanicSpiderPhase.Ascending;
                    spider.PhaseDuration = 1f;
                    spider.Timer = spider.PhaseDuration;
                }
                break;

            case MechanicSpiderPhase.Ascending:
                var ascendProgress = GetMechanicSpiderProgressCore(spider);
                var ascendEase = ascendProgress * ascendProgress * (3f - 2f * ascendProgress);
                spider.Height = MechanicSpiderLowHeight +
                    (MechanicSpiderHighHeight - MechanicSpiderLowHeight) * ascendEase;
                if (spider.Timer <= 0f)
                {
                    spider.Phase = MechanicSpiderPhase.Hidden;
                    spider.PhaseDuration = NextRange(6f, 10f);
                    spider.Timer = spider.PhaseDuration;
                    spider.Height = MechanicSpiderHighHeight;
                }
                break;
        }
    }

    private bool TrySpawnMechanicSpiderCore(MechanicSpiderEntity target)
    {
        var nearbyCells = new List<(int X, int Z)>();
        var nearbyCellsWithoutDiamonds = new List<(int X, int Z)>();
        var otherCells = new List<(int X, int Z)>();
        var otherCellsWithoutDiamonds = new List<(int X, int Z)>();

        for (var x = 0; x < MapSize; x++)
        {
            for (var z = 0; z < MapSize; z++)
            {
                if (!_openCells[x, z])
                    continue;

                var cell = (x, z);
                if (cell == _start || cell == _exit)
                    continue;

                var worldPosition = CellToWorld(cell);
                var playerDistance = Vector2.Distance(_position, worldPosition);
                if (playerDistance < AlienMinSpawnDistance)
                    continue;

                var overlapsAlien = _aliens.Any(alien =>
                    alien.Phase != AlienPhase.Hidden &&
                    Vector2.Distance(alien.Position, worldPosition) < MechanicSpiderMinSpacing);
                var overlapsSpider = _mechanicSpiders.Any(spider =>
                    !ReferenceEquals(spider, target) &&
                    spider.Phase != MechanicSpiderPhase.Hidden &&
                    Vector2.Distance(spider.Position, worldPosition) < MechanicSpiderMinSpacing);
                if (overlapsAlien || overlapsSpider)
                    continue;

                otherCells.Add(cell);
                if (!_diamonds.Contains(cell))
                    otherCellsWithoutDiamonds.Add(cell);

                if (playerDistance <= AlienNearMaxDistance)
                {
                    nearbyCells.Add(cell);
                    if (!_diamonds.Contains(cell))
                        nearbyCellsWithoutDiamonds.Add(cell);
                }
            }
        }

        var pool = nearbyCellsWithoutDiamonds.Count > 0 ? nearbyCellsWithoutDiamonds
            : nearbyCells.Count > 0 ? nearbyCells
            : otherCellsWithoutDiamonds.Count > 0 ? otherCellsWithoutDiamonds
            : otherCells;
        if (pool.Count == 0)
            return false;

        target.Position = CellToWorld(pool[_random.Next(pool.Count)]);
        var toPlayer = _position - target.Position;
        target.Yaw = MathF.Atan2(toPlayer.X, toPlayer.Y);
        target.RestingStartYaw = target.Yaw;
        return true;
    }

    private static float GetMechanicSpiderProgressCore(MechanicSpiderEntity spider) =>
        spider.PhaseDuration > 0f
            ? Math.Clamp(1f - spider.Timer / spider.PhaseDuration, 0f, 1f)
            : 1f;

    private MechanicSpiderSnapshot[] CreateMechanicSpiderSnapshotsCore()
    {
        var activeCount = _mechanicSpiders.Count(spider => spider.Phase != MechanicSpiderPhase.Hidden);
        if (activeCount == 0)
            return [];

        var snapshots = new MechanicSpiderSnapshot[activeCount];
        var index = 0;
        foreach (var spider in _mechanicSpiders)
        {
            if (spider.Phase != MechanicSpiderPhase.Hidden)
                snapshots[index++] = new MechanicSpiderSnapshot(spider.Position, spider.Height, spider.Yaw);
        }

        return snapshots;
    }

    private bool HasActiveAlienNearPlayerCore(float maxDistance)
    {
        foreach (var alien in _aliens)
        {
            if (alien.Phase == AlienPhase.Hidden)
                continue;
            if (Vector2.Distance(_position, alien.Position) <= maxDistance)
                return true;
        }
        return false;
    }

    private void ConsiderTeleportSoundCore(
        AlienEntity alien,
        LabyrinthSoundEvent candidateEvent,
        ref LabyrinthSoundEvent? bestEvent,
        ref float bestDistance)
    {
        if (_alienSoundCooldown > 0f)
            return;

        var dist = Vector2.Distance(_position, alien.Position);
        if (_aliens.Count > 1 && dist > AlienSoundHearDistance)
            return;

        if (dist < bestDistance)
        {
            bestDistance = dist;
            bestEvent = candidateEvent;
        }
    }

    private bool TrySpawnAlienCore(AlienEntity target, bool preferNear)
    {
        var nearNoDiamond = new List<(int X, int Z)>();
        var near = new List<(int X, int Z)>();
        var midNoDiamond = new List<(int X, int Z)>();
        var mid = new List<(int X, int Z)>();
        var far = new List<(int X, int Z)>();
        var relaxedSpacing = new List<(int X, int Z)>();

        for (var x = 0; x < MapSize; x++)
        {
            for (var z = 0; z < MapSize; z++)
            {
                if (!_openCells[x, z])
                    continue;
                var cell = (x, z);
                if (cell == _start || cell == _exit)
                    continue;

                var world = CellToWorld(cell);
                var playerDist = Vector2.Distance(_position, world);
                if (playerDist < AlienMinSpawnDistance)
                    continue;

                if (IsTooCloseToOtherAlienCore(target, world))
                {
                    relaxedSpacing.Add(cell);
                    continue;
                }

                var hasDiamond = _diamonds.Contains(cell);
                if (playerDist <= AlienNearMaxDistance)
                {
                    near.Add(cell);
                    if (!hasDiamond)
                        nearNoDiamond.Add(cell);
                }
                else if (playerDist <= AlienMidMaxDistance)
                {
                    mid.Add(cell);
                    if (!hasDiamond)
                        midNoDiamond.Add(cell);
                }
                else
                {
                    far.Add(cell);
                }
            }
        }

        List<(int X, int Z)> pool;
        if (preferNear)
        {
            pool = nearNoDiamond.Count > 0 ? nearNoDiamond
                : near.Count > 0 ? near
                : midNoDiamond.Count > 0 ? midNoDiamond
                : mid.Count > 0 ? mid
                : far.Count > 0 ? far
                : relaxedSpacing;
        }
        else
        {
            pool = midNoDiamond.Count > 0 ? midNoDiamond
                : mid.Count > 0 ? mid
                : nearNoDiamond.Count > 0 ? nearNoDiamond
                : near.Count > 0 ? near
                : far.Count > 0 ? far
                : relaxedSpacing;
        }

        if (pool.Count == 0)
            return false;

        var chosen = pool[_random.Next(pool.Count)];
        target.Position = CellToWorld(chosen);
        target.Color = (AlienColor)_random.Next(3);
        ResetAlienArmsCore(target);
        UpdateAlienFacingCore(target);
        return true;
    }

    private bool IsTooCloseToOtherAlienCore(AlienEntity target, Vector2 candidatePos)
    {
        foreach (var other in _aliens)
        {
            if (ReferenceEquals(other, target) || other.Phase == AlienPhase.Hidden)
                continue;
            if (Vector2.Distance(other.Position, candidatePos) < AlienMinSpacing)
                return true;
        }
        return false;
    }

    private void UpdateAlienFacingCore(AlienEntity alien)
    {
        var toPlayer = _position - alien.Position;
        if (toPlayer.LengthSquared() > 1e-6f)
            alien.Yaw = MathF.Atan2(toPlayer.X, toPlayer.Y);
    }

    private void ResetAlienArmsCore(AlienEntity alien)
    {
        alien.LeftArmAngle = NextRange(0.05f, 0.25f);
        alien.RightArmAngle = NextRange(0.05f, 0.25f);
        alien.LeftArmTarget = PickArmTargetAngle();
        alien.RightArmTarget = PickArmTargetAngle();
        alien.LeftArmTimer = NextRange(0.7f, 2.2f);
        alien.RightArmTimer = NextRange(0.7f, 2.2f);
    }

    private void UpdateAlienArmsCore(AlienEntity alien, float dt)
    {
        alien.LeftArmTimer -= dt;
        if (alien.LeftArmTimer <= 0f)
        {
            alien.LeftArmTarget = PickArmTargetAngle();
            alien.LeftArmTimer = NextRange(1.0f, 3.0f);
        }

        alien.RightArmTimer -= dt;
        if (alien.RightArmTimer <= 0f)
        {
            alien.RightArmTarget = PickArmTargetAngle();
            alien.RightArmTimer = NextRange(1.0f, 3.0f);
        }

        var blend = 1f - MathF.Exp(-2.4f * dt);
        alien.LeftArmAngle += (alien.LeftArmTarget - alien.LeftArmAngle) * blend;
        alien.RightArmAngle += (alien.RightArmTarget - alien.RightArmAngle) * blend;
    }

    private float PickArmTargetAngle() =>
        _random.NextDouble() < 0.55
            ? NextRange(0.85f, 1.45f) // Reach forward toward the player
            : NextRange(0.05f, 0.30f); // Relax downward

    private static float GetAlienProgress(AlienEntity alien) => alien.PhaseDuration > 0f
        ? Math.Clamp(1f - alien.Timer / alien.PhaseDuration, 0f, 1f)
        : 1f;

    private AlienSnapshot[] CreateAlienSnapshotsCore()
    {
        List<AlienSnapshot>? list = null;
        foreach (var alien in _aliens)
        {
            if (alien.Phase == AlienPhase.Hidden)
                continue;

            list ??= new List<AlienSnapshot>(_aliens.Count);
            if (alien.Phase == AlienPhase.Visible)
            {
                list.Add(new AlienSnapshot(alien.Position, alien.Yaw, 1f, 1f, 0f, 1f, 0f, 1f, false, alien.Color, alien.LeftArmAngle, alien.RightArmAngle));
                continue;
            }

            var p = GetAlienProgress(alien);
            if (alien.Phase == AlienPhase.Appearing)
            {
                var inv = 1f - p;
                var easeOut = 1f - inv * inv * inv;
                var scaleXZ = 0.25f + 0.75f * easeOut;
                var scaleY = 1.55f - 0.55f * easeOut;
                var heightOffset = (1f - easeOut) * 0.14f;
                var alpha = Math.Clamp(p * 1.25f, 0f, 1f);
                var beam = MathF.Sin(p * MathF.PI);
                list.Add(new AlienSnapshot(alien.Position, alien.Yaw, scaleXZ, scaleY, heightOffset, alpha, beam, p, true, alien.Color, alien.LeftArmAngle, alien.RightArmAngle));
                continue;
            }

            // Disappearing: stretch upward into a thin fading beam
            var easeIn = p * p;
            var outScaleXZ = 1f - 0.88f * easeIn;
            var outScaleY = 1f + 0.85f * easeIn;
            var outHeightOffset = easeIn * 0.35f;
            var outAlpha = Math.Clamp(1f - p * 1.15f, 0f, 1f);
            var outBeam = MathF.Sin(p * MathF.PI);
            list.Add(new AlienSnapshot(alien.Position, alien.Yaw, outScaleXZ, outScaleY, outHeightOffset, outAlpha, outBeam, p, false, alien.Color, alien.LeftArmAngle, alien.RightArmAngle));
        }

        return list == null ? [] : list.ToArray();
    }

    private bool CheckEnemyHitCore()
    {
        foreach (var alien in _aliens)
        {
            if (alien.Phase == AlienPhase.Hidden || alien.Phase == AlienPhase.Disappearing)
                continue;
            if (alien.Phase == AlienPhase.Appearing && GetAlienProgress(alien) < 0.70f)
                continue;
            if (Vector2.Distance(_position, alien.Position) < AlienTouchRadius)
                return true;
        }

        foreach (var spider in _mechanicSpiders)
        {
            if (spider.Phase != MechanicSpiderPhase.Hidden &&
                spider.Height <= MechanicSpiderTouchHeight &&
                Vector2.Distance(_position, spider.Position) < MechanicSpiderTouchRadius)
                return true;
        }

        return false;
    }

    private DiamondColor PickDiamondColorForLevel()
    {
        if (_level == 1)
            return DiamondColor.Blue;

        var values = Enum.GetValues<DiamondColor>();
        var next = _diamondColor;
        while (next == _diamondColor)
            next = values[_random.Next(values.Length)];
        return next;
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
    bool IsAppearing,
    AlienColor Color,
    float LeftArmAngle,
    float RightArmAngle);

public sealed record MechanicSpiderSnapshot(
    Vector2 Position,
    float Height,
    float Yaw);

public sealed record LabyrinthSnapshot(
    (int X, int Z)[] OpenCells,
    (int X, int Z)[] Diamonds,
    (int X, int Z) StartCell,
    (int X, int Z) ExitCell,
    (int X, int Z) ExitApproach,
    bool ExitUnlocked,
    bool IsLevelTransferActive,
    float LevelTransferProgress,
    bool IsAlienHitPending,
    float AlienHitProgress,
    bool IsLevelArrivalActive,
    float LevelArrivalProgress,
    Vector2 Position,
    float Yaw,
    int Revision,
    AlienSnapshot[] Aliens,
    MechanicSpiderSnapshot[] MechanicSpiders,
    DiamondColor DiamondColor);
