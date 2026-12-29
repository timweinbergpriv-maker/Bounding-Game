using System.Collections.Concurrent;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Bounding.Sim;

/// <summary>
/// Leaves a field out of saved matches. Only for what can be worked out again from the rest,
/// such as a cache. In a loaded match the field holds what the constructor of its owner made
/// or, for objects that came up during the match, an empty collection or the default value.
/// </summary>
[AttributeUsage(AttributeTargets.Field)]
internal sealed class NotSavedAttribute : Attribute;

/// <summary>
/// What a running match consists of, read from the types themselves: every field of every type
/// that can be reached from the start is saved unless it is marked <see cref="NotSavedAttribute"/>.
/// New fields are therefore part of saved matches without anyone having to think of it.
/// </summary>
internal sealed class StateSchema
{
    private const BindingFlags OwnFields =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

    private static readonly ConcurrentDictionary<Type, FieldInfo[]> KnownFields = new();

    private readonly SortedDictionary<string, Type> _types = new(StringComparer.Ordinal);
    private readonly HashSet<Type> _visited = [];
    private readonly Dictionary<string, Type> _definitions = new(StringComparer.Ordinal);
    private readonly Lazy<HashSet<Type>> _setUp = new(FindSetUp);
    private readonly List<string> _problems = [];
    private readonly Assembly _assembly;
    private readonly Lazy<StateLayout> _layout;

    public StateSchema(params Type[] roots)
    {
        _assembly = roots[0].Assembly;
        _layout = new(() => StateLayout.Of(this));
        foreach (var root in roots) Visit(root, root.Name);
        Fingerprint = Describe();
        foreach (var type in _visited.Select(DefinitionOf)) _definitions.TryAdd(DefinitionName(type), type);
        foreach (var type in _visited.Select(DefinitionOf))
            foreach (var former in type.GetCustomAttributes<FormerNameAttribute>(inherit: false))
                _definitions.TryAdd(former.Name.Contains('.') ? former.Name : DefinitionName(type)[..(DefinitionName(type).LastIndexOfAny(['.', '+']) + 1)] + former.Name, type);
    }

    /// <summary>The schema of a match with everything in it.</summary>
    public static StateSchema Match { get; } = new(typeof(GameMap), typeof(Simulation), typeof(IBot[]), typeof(ScenarioRun));

    /// <summary>
    /// Types and values of enumerations that earlier versions saved and that were deleted on purpose, by their full names, such
    /// as "Bounding.Sim.OldAction" or "Bounding.Sim.Deed.Old". Older matches go on without them. A renamed one gets a <see cref="FormerNameAttribute"/> instead.
    /// </summary>
    public static IReadOnlySet<string> Removed { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
    };

    /// <summary>The description of the types that goes into every file.</summary>
    public StateLayout Layout => _layout.Value;

    /// <summary>Every type of the match, always in the same order.</summary>
    public IEnumerable<Type> Types => _visited.OrderBy(NameOf, StringComparer.Ordinal);

    /// <summary>Changes whenever the types do, so that a file from another version of the game is recognised.</summary>
    public string Fingerprint { get; }

    /// <summary>Fields that cannot be saved. Has to be empty.</summary>
    public IReadOnlyList<string> Problems => _problems;

    /// <summary>The type of that name if a match can contain it, so that a file cannot ask for any other.</summary>
    public Type? Find(string name) => _types.GetValueOrDefault(name);

    public static string NameOf(Type type) => type.ToString();

    /// <summary>The type itself, or for one with type arguments the general form of it.</summary>
    public static Type DefinitionOf(Type type) => type.IsGenericType ? type.GetGenericTypeDefinition() : type;

    /// <summary>The name of a type without its type arguments.</summary>
    public static string DefinitionName(Type type) => DefinitionOf(type).FullName ?? type.Name;

    /// <summary>The type that has or once had the name. Null if a match cannot contain it.</summary>
    public Type? Definition(string name) => _definitions.GetValueOrDefault(name);

    /// <summary>True for objects that exist as soon as a match does, so that loading only fills them.</summary>
    public bool IsSetUp(Type type) => _setUp.Value.Contains(type);

    /// <summary>The name as it stands in the code: the compiler decorates those of properties and parameters.</summary>
    public static string PlainName(string name) => name.StartsWith('<') && name.IndexOf('>') is > 1 and var end ? name[1..end] : name;
    public static string PlainName(FieldInfo field) => PlainName(field.Name);

    /// <summary>Whether a field has or once had that name.</summary>
    public static bool IsCalled(FieldInfo field, string name) =>
        field.Name == name || field.GetCustomAttributes<FormerNameAttribute>().Any(former => former.Name == name || former.Name == PlainName(name));

    /// <summary>
    /// Why the content of a field cannot be guessed for a match saved before the field existed, and what to do
    /// about it. Null when it can.
    /// </summary>
    public static string? WhyNotFilled(FieldInfo field) => Reasons.GetOrAdd(field, static field =>
    {
        const string Advice = "[IfMissing(Wert)] an das Feld schreiben oder [IfMissing(From = nameof(Methode))], bei Eigenschaften mit field: davor.";
        var type = field.FieldType;
        if (field.GetCustomAttribute<IfMissingAttribute>() is { } rule)
        {
            if (rule.From is not { } from) return rule.Value is not null || type.IsValueType || IsOptional(field) || EmptyOf(type) is not null ? null : "Null ist hier nicht erlaubt. " + Advice;
            if (field.DeclaringType!.IsValueType) return "From geht nur in Klassen.";
            return field.DeclaringType.GetMethod(from, OwnFields, []) is { } method && type.IsAssignableFrom(method.ReturnType) ? null : $"Eine Methode {from}, die {type.Name} zurückgibt, fehlt.";
        }
        if (CollectionShape.Of(type) is not null || IsOwnedByMatch(type) || IsOptional(field)) return null;
        if (!type.IsValueType) return "Es darf nicht leer sein. " + Advice;
        return IsSetByConstructor(field) ? "Der Konstruktor gibt ihm einen Wert. " + Advice : null;
    });

    /// <summary>What there is only once in a match, so that a new field for it can always be filled.</summary>
    public static bool IsOwnedByMatch(Type type) => type == typeof(World) || type == typeof(GameMap) || type == typeof(Simulation);

    /// <summary>A new empty collection for a field of that type. Null if it takes none.</summary>
    public static object? EmptyOf(Type type) =>
        CollectionShape.Of(type) is not null ? Activator.CreateInstance(type)
        : type.IsArray ? Array.CreateInstance(type.GetElementType()!, 0)
        : type is { IsInterface: true, IsGenericType: true } && type.GetGenericArguments() is [var item] && type.IsAssignableFrom(item.MakeArrayType()) ? Array.CreateInstance(item, 0)
        : null;

    private static readonly ConcurrentDictionary<FieldInfo, string?> Reasons = new();

    private static bool IsOptional(FieldInfo field)
    {
        if (field.FieldType.IsValueType) return Nullable.GetUnderlyingType(field.FieldType) is not null;
        return new NullabilityInfoContext().Create(field).ReadState == NullabilityState.Nullable;
    }

    /// <summary>Looks for the instruction that stores into the field. Initial values stand in the constructor as well.</summary>
    private static bool IsSetByConstructor(FieldInfo field)
    {
        const byte Store = 0x7D;
        var owner = field.DeclaringType!;
        foreach (var constructor in owner.GetConstructors(OwnFields))
        {
            var code = constructor.GetMethodBody()?.GetILAsByteArray() ?? [];
            for (var i = 0; i + 4 < code.Length; i++)
                if (code[i] == Store && Stored(BitConverter.ToInt32(code, i + 1)) is { } stored && stored.Name == field.Name && stored.DeclaringType == owner) return true;
        }
        return false;

        FieldInfo? Stored(int token)
        {
            // A field of this module, or one of a type with arguments.
            if (token >>> 24 is not (0x04 or 0x0A)) return null;
            try
            {
                return owner.Module.ResolveField(token, owner.IsGenericType ? owner.GetGenericArguments() : null, null);
            }
            catch (ArgumentException)
            {
                return null;
            }
        }
    }

    private static HashSet<Type> FindSetUp()
    {
        var found = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var open = new Stack<object>([new Simulation(new GameMap(8, 8), 0)]);
        while (open.TryPop(out var next))
        {
            if (!found.Add(next) || next.GetType().Assembly != typeof(Simulation).Assembly) continue;
            foreach (var field in Fields(next.GetType()))
                if (!field.FieldType.IsValueType && field.GetValue(next) is { } value and not string) open.Push(value);
        }
        return [.. found.Select(item => item.GetType())];
    }

    /// <summary>The saved fields of a type including the inherited ones, always in the same order.</summary>
    public static FieldInfo[] Fields(Type type) => KnownFields.GetOrAdd(type, static type =>
        [.. AllFields(type).Where(field => !field.IsDefined(typeof(NotSavedAttribute)))]);

    public static IEnumerable<FieldInfo> AllFields(Type type)
    {
        var inherited = type.BaseType is { } parent && parent != typeof(object) && parent != typeof(ValueType) ? AllFields(parent) : [];
        return inherited.Concat(type.GetFields(OwnFields).OrderBy(field => field.Name, StringComparer.Ordinal));
    }

    /// <summary>True for values that are written as they are: numbers, truth values and enumerations.</summary>
    public static bool IsPlain(Type type) => (type.IsPrimitive && type != typeof(nint) && type != typeof(nuint)) || type.IsEnum;

    private void Visit(Type type, string path)
    {
        if (!_visited.Add(type) || IsPlain(type) || type == typeof(string)) return;

        if (Nullable.GetUnderlyingType(type) is { } value)
        {
            Visit(value, path);
        }
        else if (type.IsArray)
        {
            if (type.GetArrayRank() == 1) _types[NameOf(type)] = type;
            else _problems.Add($"{path}: Felder mit mehreren Dimensionen werden nicht gespeichert.");
            Visit(type.GetElementType()!, path);
        }
        else if (typeof(Delegate).IsAssignableFrom(type) || type.IsPointer || type.IsByRef || type == typeof(object))
        {
            _problems.Add($"{path}: {type.Name} lässt sich nicht speichern. Als eigene Klasse mit Feldern schreiben oder, "
                + $"wenn es nur ein Zwischenspeicher ist, mit [NotSaved] kennzeichnen.");
        }
        else if (CollectionShape.Of(type) is { } shape)
        {
            _types[NameOf(type)] = type;
            foreach (var slot in shape.Slots) Visit(slot, path);
        }
        else if (type.IsGenericType && type.GetGenericTypeDefinition() is var open
            && (open == typeof(IReadOnlyList<>) || open == typeof(IReadOnlyCollection<>) || open == typeof(IEnumerable<>)))
        {
            Visit(typeof(List<>).MakeGenericType(type.GetGenericArguments()), path);
            Visit(type.GetGenericArguments()[0].MakeArrayType(), path);
        }
        else if (type.Assembly == _assembly || type.IsValueType)
        {
            if (type is { IsAbstract: false, IsValueType: false }) _types[NameOf(type)] = type;
            foreach (var field in Fields(type)) Visit(field.FieldType, $"{type.Name}.{field.Name}");
            if (type.IsSealed) return;
            foreach (var variant in _assembly.GetTypes().Where(other => other != type && type.IsAssignableFrom(other))) Visit(variant, variant.Name);
        }
        else
        {
            _problems.Add($"{path}: Für {type} fehlt eine Form in CollectionShape.");
        }
    }

    private string Describe()
    {
        var text = new StringBuilder();
        foreach (var type in Types)
        {
            text.Append(NameOf(type));
            if (type.IsEnum) text.Append(':').AppendJoin(',', Enum.GetNames(type).Zip(Enum.GetValuesAsUnderlyingType(type).Cast<object>()));
            else if (!IsPlain(type) && !type.IsArray && type.Assembly == _assembly)
                foreach (var field in Fields(type)) text.Append(';').Append(field.Name).Append(' ').Append(NameOf(field.FieldType));
            text.Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())), 0, 8);
    }
}

/// <summary>How the entries of a collection are taken out and put back. An entry has one or two slots.</summary>
internal abstract class CollectionShape
{
    private static readonly ConcurrentDictionary<Type, CollectionShape?> Known = new();

    public abstract Type[] Slots { get; }

    /// <summary>The slots of all entries one after the other, in the order in which they go back in.</summary>
    public abstract IReadOnlyList<object?> Take(object collection);

    /// <summary>Replaces whatever is in the collection.</summary>
    public abstract void Put(object collection, object?[] slots);

    public static CollectionShape? Of(Type type) => Known.GetOrAdd(type, static type =>
    {
        if (!type.IsGenericType) return null;
        var open = type.GetGenericTypeDefinition();
        var shape = open == typeof(List<>) || open == typeof(HashSet<>) ? typeof(BagShape<>)
            : open == typeof(Queue<>) ? typeof(QueueShape<>)
            : open == typeof(Dictionary<,>) || open == typeof(SortedDictionary<,>) ? typeof(DictionaryShape<,>)
            : open == typeof(PriorityQueue<,>) ? typeof(PriorityQueueShape<,>)
            : null;
        return shape is null ? null : (CollectionShape)Activator.CreateInstance(shape.MakeGenericType(type.GetGenericArguments()))!;
    });

    private sealed class BagShape<T> : CollectionShape
    {
        public override Type[] Slots { get; } = [typeof(T)];
        public override IReadOnlyList<object?> Take(object collection) => [.. ((ICollection<T>)collection).Select(item => (object?)item)];

        public override void Put(object collection, object?[] slots)
        {
            var bag = (ICollection<T>)collection;
            bag.Clear();
            foreach (var item in slots) bag.Add((T)item!);
        }
    }

    private sealed class QueueShape<T> : CollectionShape
    {
        public override Type[] Slots { get; } = [typeof(T)];
        public override IReadOnlyList<object?> Take(object collection) => [.. ((Queue<T>)collection).Select(item => (object?)item)];

        public override void Put(object collection, object?[] slots)
        {
            var queue = (Queue<T>)collection;
            queue.Clear();
            foreach (var item in slots) queue.Enqueue((T)item!);
        }
    }

    private sealed class DictionaryShape<TKey, TValue> : CollectionShape where TKey : notnull
    {
        public override Type[] Slots { get; } = [typeof(TKey), typeof(TValue)];

        public override IReadOnlyList<object?> Take(object collection) =>
            [.. ((IDictionary<TKey, TValue>)collection).SelectMany(pair => new object?[] { pair.Key, pair.Value })];

        public override void Put(object collection, object?[] slots)
        {
            var dictionary = (IDictionary<TKey, TValue>)collection;
            dictionary.Clear();
            for (var i = 0; i < slots.Length; i += 2) dictionary.Add((TKey)slots[i]!, (TValue)slots[i + 1]!);
        }
    }

    private sealed class PriorityQueueShape<TElement, TPriority> : CollectionShape
    {
        public override Type[] Slots { get; } = [typeof(TElement), typeof(TPriority)];

        public override IReadOnlyList<object?> Take(object collection) =>
            [.. ((PriorityQueue<TElement, TPriority>)collection).UnorderedItems.SelectMany(item => new object?[] { item.Element, item.Priority })];

        public override void Put(object collection, object?[] slots)
        {
            var queue = (PriorityQueue<TElement, TPriority>)collection;
            queue.Clear();
            // All at once: entries taken out in the order of the heap then keep their places, also equal ones.
            queue.EnqueueRange(slots.Chunk(2).Select(entry => ((TElement)entry[0]!, (TPriority)entry[1]!)));
        }
    }
}
