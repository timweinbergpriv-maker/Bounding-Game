using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Bounding.Game;

/// <summary>The manual: chapters on the left, their pages beside them, and the open page. Opened from the title screen or from the pause menu.</summary>
public partial class ManualScreen(Action close) : MenuPage("Nachschlagewerk", close)
{
    private const float ChapterShare = 0.18f;
    private const float EntryShare = 0.4f;
    private const float LabelWidth = 230;
    private const float SignHeight = 34;
    private const int BarSpace = 14;

    private readonly IReadOnlyList<ManualChapter> _chapters = Manual.Write();

    /// <summary>The pages in the list, in its order.</summary>
    private readonly List<ManualPage> _shown = [];
    private readonly LineEdit _search = new() { PlaceholderText = "Suchen", ClearButtonEnabled = false };
    private VBoxContainer _list = null!;
    private VBoxContainer _entries = null!;
    private VBoxContainer _page = null!;

    protected override void Fill()
    {
        _list = AddColumn(0, ChapterShare, separation: 8);
        _entries = AddColumn(ChapterShare, EntryShare, separation: 2);
        _page = AddColumn(EntryShare, 1, separation: 14);
        // The bar for scrolling stands beside the text, not on it.
        _page.GetParent<ScrollContainer>().AddThemeConstantOverride("scrollbar_h_separation", BarSpace);
        foreach (var chapter in _chapters) _list.AddChild(new ChoiceEntry(chapter.Name, 25, () => OpenChapter(chapter)).Explain(chapter.Help));
        AddSearch();
        AddAction("Zurück", "Schließt das Nachschlagewerk.", Close);

        OpenChapter(_chapters[0]);
        _list.GetChild<ChoiceEntry>(0).GrabFocus();
    }

    private void AddSearch()
    {
        foreach (var state in new[] { "normal", "focus" })
            _search.AddThemeStyleboxOverride(state, new StyleBoxFlat { DrawCenter = false, BorderColor = new Color(MenuStyle.Ink, state == "focus" ? 1 : 0.4f), BorderWidthBottom = 2, ContentMarginBottom = 4 });
        foreach (var part in new[] { "font_color", "caret_color", "font_selected_color" }) _search.AddThemeColorOverride(part, MenuStyle.Ink);
        _search.AddThemeColorOverride("selection_color", new Color(MenuStyle.Ink, 0.16f));
        _search.AddThemeColorOverride("font_placeholder_color", new Color(MenuStyle.Ink, 0.5f));
        _search.AddThemeFontOverride("font", MenuStyle.Regular);
        _search.AddThemeFontSizeOverride("font_size", 20);
        _search.Explain("Zeigt alle Seiten, in denen das Wort vorkommt.");
        _search.TextChanged += Search;
        AddChild(_search);
        _search.SetAnchorsPreset(LayoutPreset.TopRight);
        _search.OffsetLeft = -Right - 300;
        _search.OffsetRight = -Right;
        _search.OffsetTop = 116;
        _search.OffsetBottom = 152;
    }

    private void OpenChapter(ManualChapter chapter)
    {
        _search.Text = "";
        ShowChapter(chapter);
        Open(chapter.Pages[0]);
    }

    private void ShowChapter(ManualChapter? chapter)
    {
        for (var i = 0; i < _chapters.Count; i++) _list.GetChild<ChoiceEntry>(i).Chosen = _chapters[i] == chapter;
        if (chapter is not null) ShowEntries(chapter.Pages);
    }

    private void Search(string wanted)
    {
        wanted = wanted.Trim();
        if (wanted.Length == 0)
        {
            OpenChapter(_chapters[0]);
            return;
        }
        ShowChapter(null);
        // Whoever looks for a tank wants its page before all those that only mention it.
        var found = _chapters.SelectMany(chapter => chapter.Pages).Where(page => Mentions(page, wanted))
            .OrderBy(page => Contains(page.Title, wanted) ? 0 : 1).ToList();
        ShowEntries(found);
        if (found.Count > 0) Open(found[0]);
        else
        {
            Clear(_page);
            _page.AddChild(Paragraph("Dazu gibt es keine Seite.", 18, MenuStyle.FaintInk));
        }
    }

    private static bool Mentions(ManualPage page, string wanted) => Contains(page.Title, wanted) || page.Text.Any(text => Contains(text, wanted))
        || page.Facts.Concat(page.More?.Facts ?? []).Any(fact => Contains(fact.Label, wanted) || Contains(fact.Value, wanted))
        || page.Signs.Any(sign => Contains(sign.Name, wanted) || Contains(sign.Help, wanted));

    private static bool Contains(string text, string wanted) => Words.Of(text).Contains(wanted, StringComparison.CurrentCultureIgnoreCase);

    private void ShowEntries(IEnumerable<ManualPage> pages)
    {
        Clear(_entries);
        _shown.Clear();
        foreach (var page in pages)
        {
            var entry = new ChoiceEntry(page.Title, 20, () => Open(page));
            _entries.AddChild(entry);
            _shown.Add(page);
        }
    }

    /// <summary>Goes to a page that another one points to, in whichever chapter it stands.</summary>
    private void Follow(ManualPage page)
    {
        _search.Text = "";
        ShowChapter(_chapters.First(chapter => chapter.Pages.Contains(page)));
        Open(page);
        _entries.GetChild<ChoiceEntry>(_shown.IndexOf(page)).GrabFocus();
    }

    private void Open(ManualPage page)
    {
        for (var i = 0; i < _shown.Count; i++) _entries.GetChild<ChoiceEntry>(i).Chosen = _shown[i] == page;
        Clear(_page);
        AddTitle(page);
        foreach (var text in page.Text) _page.AddChild(Paragraph(text, 18, MenuStyle.Ink));
        AddTable(page.Facts);
        if (page.More is { } more)
        {
            _page.AddChild(Paragraph(more.Caption, 18, MenuStyle.Ink, isBold: true));
            AddTable(more.Facts);
        }
        foreach (var sign in page.Signs) AddSign(sign);
        AddLinks(page.Links);
    }

    private void AddTitle(ManualPage page)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 20);
        if (page.Sign is { } sign) row.AddChild(new SignPicture(sign, SignHeight));
        var title = MenuStyle.Text(page.Title, 34, MenuStyle.Ink);
        title.LabelSettings.Font = MenuStyle.Bold;
        row.AddChild(title);
        _page.AddChild(row);
        if (page.Key is not { } key) return;
        var where = key.Place == KeyPlace.Card ? Words.Of($"Taste auf der Befehlskarte: {key.KeyName}") : Words.Of($"Taste: {key.KeyName}");
        _page.AddChild(Paragraph(where, 18, MenuStyle.FaintInk));
    }

    private void AddTable(IEnumerable<ManualFact> facts)
    {
        var table = new VBoxContainer();
        table.AddThemeConstantOverride("separation", 7);
        foreach (var fact in facts)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 20);
            var label = Paragraph(fact.Label, 18, MenuStyle.FaintInk);
            label.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            label.CustomMinimumSize = new Vector2(LabelWidth, 0);
            row.AddChild(label);
            row.AddChild(Paragraph(fact.Value, 18, MenuStyle.Ink));
            table.AddChild(row);
            table.AddChild(Rule());
        }
        if (table.GetChildCount() > 0) _page.AddChild(table);
        else table.Free();
    }

    private void AddSign(ManualSign sign)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 24);
        row.AddChild(new SignPicture(sign.Sign, SignHeight));
        var name = MenuStyle.Text(sign.Name, 18, MenuStyle.Ink);
        name.CustomMinimumSize = new Vector2(170, 0);
        row.AddChild(name);
        if (sign.Help.Length > 0) row.AddChild(Paragraph(sign.Help, 18, MenuStyle.FaintInk));
        _page.AddChild(row);
    }

    private void AddLinks(object[] topics)
    {
        if (topics.Length == 0) return;
        var row = new HFlowContainer();
        row.AddThemeConstantOverride("h_separation", 26);
        var caption = MenuStyle.Text("Siehe auch", 18, MenuStyle.FaintInk);
        caption.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(caption);
        foreach (var topic in topics.Distinct())
        {
            var page = _chapters.SelectMany(chapter => chapter.Pages).First(page => page.Topic.Equals(topic));
            row.AddChild(new ChoiceEntry(page.Title, 18, () => Follow(page), isAction: true).Explain("Öffnet diese Seite."));
        }
        _page.AddChild(row);
    }

    private static void Clear(Container column)
    {
        foreach (var child in column.GetChildren())
        {
            column.RemoveChild(child);
            child.QueueFree();
        }
        column.GetParent<ScrollContainer>().ScrollVertical = 0;
    }

    /// <summary>A map symbol as part of a page.</summary>
    private sealed partial class SignPicture : Control
    {
        private readonly TacticalSign _sign;
        private readonly float _height;

        public SignPicture(TacticalSign sign, float height)
        {
            (_sign, _height) = (sign, height);
            MouseFilter = MouseFilterEnum.Ignore;
            // All as wide as the widest, so that the texts beside them line up.
            CustomMinimumSize = new Vector2(1.6f, 1.55f) * height;
            SizeFlagsVertical = SizeFlags.ShrinkCenter;
        }

        public override void _Draw()
        {
            var bounds = _sign.Bounds(_height);
            _sign.Draw(this, CustomMinimumSize / 2 - bounds.GetCenter(), _height);
        }
    }
}
