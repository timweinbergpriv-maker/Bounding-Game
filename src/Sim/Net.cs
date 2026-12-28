using System.Numerics;

namespace Bounding.Sim;

/// <summary>What a squad can ask of the others over the radio.</summary>
internal enum Need : byte
{
    CoveringFire,
    Medic,
    Smoke,
    Reinforcement,
    Ammunition,
}

/// <summary>What the asking squad is up to. It decides how long the help is needed.</summary>
internal enum Occasion : byte
{
    Flank,
    Pinned,
    Stalled,
    BreakAway,
    Wounded,
    Hidden,
    Outnumbered,
    Low,
}

/// <summary>One squad asked for something, and these are the squads that said yes.</summary>
internal sealed class Request(Squad asker, Need need, Occasion occasion, Vector2 place, int tick, Vector2? enemy = null)
{
    /// <summary>For smoke: the enemy it is to stand against, or null for one cloud right at the place.</summary>
    public Vector2? Enemy => enemy;

    public Squad Asker => asker;
    public Need Need => need;
    public Occasion Occasion => occasion;

    /// <summary>Where the help is to take effect: the enemy to keep down, or the men to look after.</summary>
    public Vector2 Place => place;
    public int Tick => tick;

    /// <summary>Everyone who took it on, from the moment the asker called.</summary>
    public List<Squad> Helpers { get; } = [];

    /// <summary>Those of them who have said so on the radio. Only they count for the asker.</summary>
    public List<Squad> Standing { get; } = [];

    /// <summary>The asker is about to be where the fire goes: whoever fires blindly at the place stops.</summary>
    public bool IsFireShifted { get; set; }

    /// <summary>What was asked for has been handed over. There is nothing more to come.</summary>
    public bool IsSettled { get; set; }
}

/// <summary>
/// The radio net of the squads among themselves. A squad asks, the others weigh it against what
/// they are doing, and the best placed one takes it on or the nearest says why not. Whatever
/// is agreed here is said on the radio, so the player can follow it.
/// </summary>
/// <remarks>
/// New kinds of help need a <see cref="Need"/>, an answer in Tactics.Consider and what the
/// helper then does in Tactics.Help; asking, answering and ending are the same for all.
/// </remarks>
internal sealed class Net(World world)
{
    private const float HelpRange = 250;
    private const float RefusalRange = 150;
    private const float SecondsBetweenRequests = 40;
    private const float SecondsAfterRefusal = 90;
    private const float ShiftSeconds = 2;
    private const float SecondsAfterSilence = 10;
    private const int MostHelpers = 2;

    private static readonly PerceptionValues Rules = Balance.Default.Perception;

    private readonly List<Request> _requests = [];
    private readonly List<Answer> _answers = [];
    private readonly Dictionary<(int Squad, Need Need), int> _mayAskFrom = [];

    /// <summary>Something said in reply, a moment after the call it answers.</summary>
    private sealed class Answer(int tick, Squad speaker, Squad to, string text)
    {
        public int Tick => tick;
        public Squad Speaker => speaker;
        public Squad To => to;
        public string Text => text;
    }

    /// <summary>A side whose squads settle nothing among themselves, to measure what the net is worth.</summary>
    public int? QuietPlayer { get; set; }

    /// <summary>The squads that would take the request on right now, the best placed first.</summary>
    public List<Squad> Able(Squad asker, Need need, Occasion occasion, Vector2 place) =>
        Able(Offers(new Request(asker, need, occasion, place, world.Tick)), need);

    private static List<Squad> Able(List<(Squad Squad, float Worth, string? Refusal)> offers, Need need) =>
        [.. offers.Where(offer => offer.Refusal is null)
            .OrderByDescending(offer => offer.Worth).ThenBy(offer => offer.Squad.Id)
            .Take(need == Need.CoveringFire ? MostHelpers : 1).Select(offer => offer.Squad)];

    /// <summary>
    /// Calls for help with the given words. Returns null when the squad stays silent: nobody is
    /// there to hear it, it has help already, or it asked only a moment ago.
    /// </summary>
    /// <param name="chosen">The helpers the asker has planned with, from <see cref="Able"/>.</param>
    /// <param name="towards">For smoke: the enemy to hide from.</param>
    public Request? Ask(Squad asker, Need need, Occasion occasion, Vector2 place, string words, List<Squad>? chosen = null, Vector2? towards = null)
    {
        // Help that stands is kept. Only a planned move, for which the asker has picked his helpers, starts anew.
        var hasHelp = _requests.Exists(request => request.Asker == asker && request.Need == need && request.Helpers.Count > 0);
        if (chosen is null && (hasHelp || world.Tick < _mayAskFrom.GetValueOrDefault((asker.Id, need)))) return null;
        var request = new Request(asker, need, occasion, place, world.Tick, towards);
        var offers = Offers(request);
        // Nobody who could even answer: then there is no point in calling.
        if (!offers.Exists(offer => offer.Refusal is not ""))
        {
            _mayAskFrom[(asker.Id, need)] = world.Tick + World.Ticks(SecondsAfterSilence);
            return null;
        }

        var helpers = chosen ?? Able(offers, need);
        if (need == Need.Smoke) return AskForSmoke(request, words, helpers, offers);
        foreach (var old in _requests.Where(old => old.Asker == asker && old.Need == need).ToList())
        {
            _requests.Remove(old);
            foreach (var helper in old.Helpers.Except(helpers)) helper.Tactics.EndHelp(old);
        }
        _requests.Add(request);
        world.Report(asker, words);
        foreach (var helper in helpers)
        {
            request.Helpers.Add(helper);
            helper.Tactics.Help(request);
        }
        _mayAskFrom[(asker.Id, need)] = world.Tick + World.Ticks(helpers.Count > 0 ? SecondsBetweenRequests : SecondsAfterRefusal);
        if (helpers.Count > 0) return request;

        // Nobody can: the nearest one who has a reason says it, the others keep the channel free.
        var refusal = offers
            .Where(offer => offer.Refusal!.Length > 0 && Vector2.Distance(offer.Squad.Centre, asker.Centre) < RefusalRange)
            .OrderBy(offer => Vector2.Distance(offer.Squad.Centre, asker.Centre)).FirstOrDefault();
        if (refusal.Squad is not null)
            _answers.Add(new Answer(world.Tick + World.Ticks(Rules.RadioSeconds), refusal.Squad, asker, "Negativ. " + refusal.Refusal));
        return request;
    }

    /// <summary>Smoke is thrown and done with: nothing stands, nothing has to end.</summary>
    private Request AskForSmoke(Request request, string words, List<Squad> helpers, List<(Squad Squad, float Worth, string? Refusal)> offers)
    {
        var asker = request.Asker;
        world.Report(asker, words);
        _mayAskFrom[(asker.Id, Need.Smoke)] = world.Tick + World.Ticks(helpers.Count > 0 ? SecondsBetweenRequests : SecondsAfterRefusal);
        foreach (var helper in helpers)
        {
            helper.Tactics.Help(request);
            _answers.Add(new Answer(world.Tick + World.Ticks(ShiftSeconds), helper, asker, "Rauch kommt."));
        }
        if (helpers.Count == 0 && offers.Where(offer => offer.Refusal!.Length > 0)
                .OrderBy(offer => Vector2.Distance(offer.Squad.Centre, asker.Centre)).FirstOrDefault() is { Squad: not null } refusal)
            _answers.Add(new Answer(world.Tick + World.Ticks(ShiftSeconds), refusal.Squad, asker, "Negativ. " + refusal.Refusal));
        return request;
    }

    /// <summary>The squad no longer wants what it asked for. Its helpers go back to what they were at.</summary>
    public void Withdraw(Squad asker, Need need)
    {
        foreach (var request in _requests.Where(request => request.Asker == asker && request.Need == need).ToList())
        {
            _requests.Remove(request);
            foreach (var helper in request.Helpers) helper.Tactics.EndHelp(request);
        }
    }

    /// <summary>The request the squad is helping with, or null.</summary>
    public Request? HelpedBy(Squad helper) => _requests.Find(request => request.Helpers.Contains(helper));

    /// <summary>The squads that have told the asker their help stands.</summary>
    public IEnumerable<Squad> StandingFor(Squad asker) =>
        _requests.Where(request => request.Asker == asker).SelectMany(request => request.Standing);

    /// <summary>The asker goes in. Whoever covers him takes his fire off the place and says so.</summary>
    public void GoingIn(Squad asker)
    {
        foreach (var request in _requests.Where(request => request.Asker == asker && request.Need == Need.CoveringFire && !request.IsFireShifted))
        {
            request.IsFireShifted = true;
            foreach (var helper in request.Standing)
            {
                helper.Tactics.ShiftFire();
                _answers.Add(new Answer(world.Tick + World.Ticks(ShiftSeconds), helper, asker, "Verlegen Feuer."));
            }
        }
    }

    public void Update()
    {
        for (var i = 0; i < _answers.Count; i++)
        {
            if (_answers[i].Tick > world.Tick) continue;
            world.ReportOnce(_answers[i].Speaker, _answers[i].Text, _answers[i].To);
            _answers.RemoveAt(i--);
        }
        if (world.Tick % Simulation.TicksPerSecond != 0) return;

        foreach (var request in _requests.ToList())
        {
            // A helper who was sent elsewhere or got into trouble himself is out, and says so if he had promised.
            foreach (var helper in request.Helpers.Where(helper => !helper.Tactics.Helps(request)).ToList())
            {
                request.Helpers.Remove(helper);
                helper.Tactics.EndHelp(request);
                if (request.Standing.Remove(helper) && request.Asker.Tactics.StillNeeds(request))
                    world.Report(helper, request.Need switch
                    {
                        Need.Medic => "Sanitäter bricht ab.",
                        Need.Reinforcement => "Verstärkung bricht ab.",
                        Need.Ammunition => "Munition kommt nicht.",
                        _ => "Stellen Feuerschutz ein.",
                    }, request.Asker);
            }
            if (request.Helpers.Count > 0 && request.Asker.Tactics.StillNeeds(request)) continue;
            _requests.Remove(request);
            foreach (var helper in request.Helpers) helper.Tactics.EndHelp(request);
        }
    }

    /// <summary>What every squad in reach says to the request: how much it could do, or why it cannot. An empty reason is not worth saying.</summary>
    private List<(Squad Squad, float Worth, string? Refusal)> Offers(Request request)
    {
        var asker = request.Asker;
        var offers = new List<(Squad, float, string?)>();
        if (asker.Player == QuietPlayer) return offers;
        foreach (var other in world.Squads)
        {
            if (other == asker || other.Player != asker.Player || other.Leader is null) continue;
            // A vehicle goes where the player sends it, and whoever sits in one stays there.
            if (other.Vehicle is not null || other.Ride is not null) continue;
            if (request.Need == Need.Medic != (other.Type == SquadType.Medic)) continue;
            if (request.Need == Need.Reinforcement && other.Type is not (SquadType.Rifle or SquadType.MachineGun)) continue;
            if (Vector2.Distance(other.Centre, asker.Centre) > HelpRange) continue;
            // Nobody asks the squad he came to help, nor one that is calling for the same thing.
            if (HelpedBy(asker)?.Asker == other) continue;
            if (request.Need != Need.CoveringFire && _requests.Exists(own => own.Asker == other && own.Need == request.Need)) continue;
            // Whoever is calling for cover because he is in trouble himself is in no state to give it.
            if (request.Need == Need.CoveringFire && _requests.Exists(own => own.Asker == other
                && own.Occasion is Occasion.Pinned or Occasion.BreakAway)) continue;
            var (worth, refusal) = other.Tactics.Consider(request);
            offers.Add((other, worth, refusal));
        }
        return offers;
    }
}
