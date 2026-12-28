using System;
using Godot;

namespace Bounding.Game;

/// <summary>
/// Guards a button whose effect cannot be undone: the first click shows a question on it, the
/// second one goes ahead. Leaving the button takes the question back.
/// </summary>
/// <param name="question">The question, or null when there is nothing to ask right now.</param>
public sealed class SecondClick(Func<Button> button, Func<string?> question)
{
    private string? _text;

    /// <summary>To be called once the button exists.</summary>
    public void Watch()
    {
        button().FocusExited += TakeBack;
        button().MouseExited += TakeBack;
    }

    public void Press(Action act)
    {
        if (_text is null && question() is { } words)
        {
            _text = button().Text;
            button().Text = words;
            return;
        }
        TakeBack();
        act();
    }

    private void TakeBack()
    {
        if (_text is not null) button().Text = _text;
        _text = null;
    }
}
