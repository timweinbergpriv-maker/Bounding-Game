namespace Bounding.Game;

/// <summary>What a button looks like.</summary>
public enum ButtonLook
{
    /// <summary>A dark plate with a thin border, for whatever does something.</summary>
    Plate,

    /// <summary>What most players will do next. There is one at most on a page.</summary>
    Main,

    /// <summary>One of several alternatives side by side that share a frame.</summary>
    Segment,

    /// <summary>Nothing but the text, for a button on a plate that is already there.</summary>
    Bare,

    /// <summary>One line of a list from which one is open.</summary>
    Line,
}
