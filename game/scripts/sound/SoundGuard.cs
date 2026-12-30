using Godot;

namespace Bounding.Game;

/// <summary>
/// Keeps Godot 4.8 from crashing while it mixes the sound. Whenever a volume changes, the engine puts new values in place of the old
/// ones and frees the old ones a picture later, without asking whether its sound thread is still reading them. If that
/// thread is held up just then, on a busy computer, the game crashes.
/// Waiting once in every picture until the thread is between two mixes is enough: from then on it only knows the new values.
/// </summary>
public static class SoundGuard
{
    private static bool _isRunning;

    /// <summary>To be called by the first scene, whichever it is. Further calls do nothing.</summary>
    public static void Start(SceneTree tree)
    {
        if (_isRunning) return;
        _isRunning = true;
        tree.ProcessFrame += LetMixEnd;
    }

    private static void LetMixEnd()
    {
        AudioServer.Lock();
        AudioServer.Unlock();
    }
}
