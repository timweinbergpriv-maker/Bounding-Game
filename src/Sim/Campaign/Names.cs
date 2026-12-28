namespace Bounding.Sim;

/// <summary>Makes up names, each of them only once in a platoon.</summary>
internal sealed class Names(uint seed, IEnumerable<string> taken)
{
    private static readonly string[] First =
    [
        "Anke", "Arne", "Bernd", "Björn", "Carsten", "Christa", "Dirk", "Doris", "Eike", "Frauke", "Georg", "Gerrit", "Hanno", "Heiko",
        "Helge", "Ilka", "Ines", "Ingo", "Jens", "Jörg", "Karin", "Katja", "Kerstin", "Knut", "Lutz", "Malte", "Marlies", "Marten",
        "Norbert", "Olaf", "Petra", "Rainer", "Ralf", "Rike", "Silke", "Sönke", "Stefan", "Svenja", "Thees", "Tobias", "Ulf", "Uwe", "Volker", "Wiebke",
    ];

    private static readonly string[] Last =
    [
        "Ackermann", "Asmus", "Behnke", "Bohlen", "Brandes", "Cordes", "Dierks", "Drewes", "Ehlers", "Eggers", "Fehling", "Frerichs",
        "Gerken", "Grothe", "Hagedorn", "Heitmann", "Hinrichs", "Jacobs", "Jansen", "Kessler", "Kock", "Kröger", "Lammers", "Lohmann",
        "Lüders", "Mahnke", "Meiners", "Niemann", "Oltmann", "Osterloh", "Peters", "Plate", "Rademacher", "Renken", "Rohde", "Sander",
        "Schlüter", "Schütte", "Siemer", "Stührmann", "Thode", "Tietjen", "Ulrichs", "Vagts", "Warncke", "Wessels", "Wichmann", "Wulff",
    ];

    private readonly RandomStream _random = new(seed, 0);
    private readonly HashSet<string> _taken = [.. taken];
    private readonly HashSet<string> _firstNames = [.. taken.Select(name => name[..name.IndexOf(' ')])];
    private readonly HashSet<string> _surnames = [.. taken.Select(name => name[(name.LastIndexOf(' ') + 1)..])];

    public string Next()
    {
        // On the radio everyone goes by the surname, so nobody shares one as long as there are enough. Nor a first name, to tell them apart in a list.
        for (var tries = 0; ; tries++)
        {
            var (first, surname) = (Pick(First), Pick(Last));
            var name = $"{first} {surname}";
            if (_taken.Contains(name) || tries < 500 && (_surnames.Contains(surname) || _firstNames.Contains(first))) continue;
            _taken.Add(name);
            _firstNames.Add(first);
            _surnames.Add(surname);
            return name;
        }
    }

    private string Pick(string[] names) => names[Math.Min((int)(_random.Next() * names.Length), names.Length - 1)];
}
