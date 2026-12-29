using Godot;

namespace Bounding.Game;

/// <summary>Lets the engine ask <see cref="Words"/> for the text of every label, button and explanation.</summary>
public partial class WordsTranslation : Translation
{
    // An empty answer means that there is no translation; the engine then shows the text as it is.
    public override StringName _GetMessage(StringName srcMessage, StringName context) => Words.Find(srcMessage.ToString()) ?? "";
}
