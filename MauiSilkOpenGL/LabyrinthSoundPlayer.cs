namespace MauiSilkOpenGL;

internal sealed class LabyrinthSoundPlayer : IDisposable
{
    public event Action<LabyrinthSoundEvent>? PlaybackFinished;

    private static string GetAssetPath(LabyrinthSoundEvent soundEvent) => soundEvent switch
    {
        LabyrinthSoundEvent.DiamondCollected => "Audio/diamond.mp3",
        LabyrinthSoundEvent.LastDiamondCollected => "Audio/lastdiamond.mp3",
        LabyrinthSoundEvent.DoorClosed => "Audio/doorclosed.mp3",
        LabyrinthSoundEvent.LevelComplete => "Audio/levelcomplete.mp3",
        LabyrinthSoundEvent.AlienHit => "Audio/alien.mp3",
        LabyrinthSoundEvent.AlienAppeared => "Audio/alienappear.mp3",
        LabyrinthSoundEvent.AlienDisappeared => "Audio/aliendisappear.mp3",
        _ => throw new ArgumentOutOfRangeException(nameof(soundEvent), soundEvent, null)
    };

#if ANDROID
    private readonly object _lock = new();
    private readonly List<global::Android.Media.MediaPlayer> _activePlayers = new();
    private bool _disposed;

    public void Play(LabyrinthSoundEvent soundEvent)
    {
        lock (_lock)
        {
            if (_disposed)
                return;
        }

        var assetPath = GetAssetPath(soundEvent);
        global::Android.Media.MediaPlayer? player = null;
        try
        {
            player = new global::Android.Media.MediaPlayer();
            var context = global::Android.App.Application.Context;
            var assets = context.Assets;
            var openedViaFd = false;

            if (assets != null)
            {
                try
                {
                    using var afd = assets.OpenFd(assetPath);
                    player.SetDataSource(afd.FileDescriptor, afd.StartOffset, afd.Length);
                    openedViaFd = true;
                }
                catch
                {
                    // Fall back to cache file if the asset is compressed inside the APK
                }
            }

            if (!openedViaFd)
            {
                var cachedPath = EnsureCachedFile(assetPath);
                player.SetDataSource(cachedPath);
            }

            var captured = player;
            player.Completion += (_, _) => OnPlaybackFinished(soundEvent, captured);
            player.Error += (_, _) => OnPlaybackFinished(soundEvent, captured);

            lock (_lock)
            {
                if (_disposed)
                {
                    player.Release();
                    player.Dispose();
                    return;
                }
                _activePlayers.Add(player);
            }

            player.Prepare();
            player.Start();
        }
        catch
        {
            if (player != null)
                ReleasePlayer(player);
            PlaybackFinished?.Invoke(soundEvent);
        }
    }

    private void OnPlaybackFinished(LabyrinthSoundEvent soundEvent, global::Android.Media.MediaPlayer player)
    {
        PlaybackFinished?.Invoke(soundEvent);
        ReleasePlayer(player);
    }

    private void ReleasePlayer(global::Android.Media.MediaPlayer player)
    {
        lock (_lock)
        {
            _activePlayers.Remove(player);
        }

        try { player.Release(); } catch { }
        try { player.Dispose(); } catch { }
    }

    public void Dispose()
    {
        List<global::Android.Media.MediaPlayer> toRelease;
        lock (_lock)
        {
            _disposed = true;
            toRelease = _activePlayers.ToList();
            _activePlayers.Clear();
        }

        foreach (var player in toRelease)
        {
            try { player.Release(); } catch { }
            try { player.Dispose(); } catch { }
        }
    }

#elif WINDOWS
    private readonly object _lock = new();
    private readonly Dictionary<LabyrinthSoundEvent, global::Windows.Media.Playback.MediaPlayer> _players = new();
    private bool _disposed;

    public void Play(LabyrinthSoundEvent soundEvent)
    {
        try
        {
            var assetPath = GetAssetPath(soundEvent);
            global::Windows.Media.Playback.MediaPlayer? player;

            lock (_lock)
            {
                if (_disposed)
                    return;

                if (!_players.TryGetValue(soundEvent, out player))
                {
                    var filePath = ResolveWindowsFilePath(assetPath);
                    player = new global::Windows.Media.Playback.MediaPlayer
                    {
                        AutoPlay = false,
                        Source = global::Windows.Media.Core.MediaSource.CreateFromUri(new Uri(filePath))
                    };
                    player.MediaEnded += (_, _) => PlaybackFinished?.Invoke(soundEvent);
                    player.MediaFailed += (_, _) => PlaybackFinished?.Invoke(soundEvent);
                    _players[soundEvent] = player;
                }
            }

            player.PlaybackSession.Position = TimeSpan.Zero;
            player.Play();
        }
        catch
        {
            PlaybackFinished?.Invoke(soundEvent);
            // Ignore audio playback errors so gameplay is never interrupted
        }
    }

    private static string ResolveWindowsFilePath(string assetPath)
    {
        var relative = assetPath.Replace('/', Path.DirectorySeparatorChar);
        var bundledPath = Path.Combine(AppContext.BaseDirectory, relative);
        if (File.Exists(bundledPath))
            return bundledPath;

        return EnsureCachedFile(assetPath);
    }

    public void Dispose()
    {
        List<global::Windows.Media.Playback.MediaPlayer> toDispose;
        lock (_lock)
        {
            _disposed = true;
            toDispose = _players.Values.ToList();
            _players.Clear();
        }

        foreach (var player in toDispose)
        {
            try { player.Dispose(); } catch { }
        }
    }
#else
    public void Play(LabyrinthSoundEvent soundEvent)
    {
        PlaybackFinished?.Invoke(soundEvent);
    }

    public void Dispose()
    {
    }
#endif

    private static string EnsureCachedFile(string assetPath)
    {
        var targetPath = Path.Combine(FileSystem.CacheDirectory, assetPath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(targetPath))
            return targetPath;

        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var input = FileSystem.OpenAppPackageFileAsync(assetPath).GetAwaiter().GetResult();
        using var output = File.Create(targetPath);
        input.CopyTo(output);
        return targetPath;
    }
}
