namespace Bounding.Net;

/// <summary>
/// Going on with an operation that is decided, over the line that is already there. Each player says
/// whether he wants to. As soon as everyone in the match does, it goes on without an end for all of them.
/// </summary>
public interface IPlayOn
{
    bool WantsToPlayOn { get; }

    /// <summary>Someone else in the match has asked to go on.</summary>
    bool OthersWantToPlayOn { get; }

    /// <summary>True while the match is decided and can go on. A defence cannot.</summary>
    bool CanPlayOn { get; }

    void AskToPlayOn();
    void TakeBackPlayOn();
}
