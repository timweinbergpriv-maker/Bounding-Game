namespace Bounding.Net;

/// <summary>
/// Another match with the same player over the line that is already there. Each side says whether it
/// wants one. As soon as both do, the host begins anew and both sessions report <see cref="Restarted"/>.
/// </summary>
public interface IRematch
{
    bool WantsRematch { get; }
    bool OtherWantsRematch { get; }

    /// <summary>False while the other player is not there to agree.</summary>
    bool CanRematch { get; }

    void AskForRematch();
    void TakeBackRematch();

    /// <summary>
    /// A new match has taken the place of the old one: map, player and snapshots are those of the new
    /// one from now on. Whoever listened to the old match is dropped, so the view has to be made anew.
    /// </summary>
    event Action? Restarted;
}
