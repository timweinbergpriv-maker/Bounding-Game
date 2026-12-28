using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Bounding.Sim;

/// <summary>
/// Writes objects with everything they refer to. Every object is written once and gets a
/// number, so that two references to the same soldier are one soldier again afterwards.
/// </summary>
internal sealed class StateWriter(BinaryWriter output)
{
    private readonly Dictionary<object, int> _numbers = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Type, int> _types = [];

    public void Write(object? value, Type declared)
    {
        if (StateSchema.IsPlain(declared))
        {
            WritePlain(value!);
        }
        else if (declared == typeof(string))
        {
            output.Write(value is not null);
            if (value is string text) output.Write(text);
        }
        else if (Nullable.GetUnderlyingType(declared) is { } underlying)
        {
            output.Write(value is not null);
            if (value is not null) Write(value, underlying);
        }
        else if (declared.IsValueType)
        {
            WriteFields(value!, declared);
        }
        else
        {
            WriteReference(value);
        }
    }

    private void WriteReference(object? value)
    {
        if (value is null)
        {
            output.Write7BitEncodedInt(0);
            return;
        }
        if (_numbers.TryGetValue(value, out var number))
        {
            output.Write7BitEncodedInt(number);
            return;
        }
        number = _numbers.Count + 1;
        _numbers.Add(value, number);
        output.Write7BitEncodedInt(number);

        var type = value.GetType();
        WriteType(type);
        if (value is Array array)
        {
            var element = type.GetElementType()!;
            output.Write7BitEncodedInt(array.Length);
            if (StateSchema.IsPlain(element)) output.Write(BytesOf(array, element));
            else foreach (var item in array) Write(item, element);
        }
        else if (CollectionShape.Of(type) is { } shape)
        {
            var slots = shape.Take(value);
            output.Write7BitEncodedInt(slots.Count);
            for (var i = 0; i < slots.Count; i++) Write(slots[i], shape.Slots[i % shape.Slots.Length]);
        }
        else
        {
            WriteFields(value, type);
        }
    }

    private void WriteType(Type type)
    {
        if (_types.TryGetValue(type, out var known))
        {
            output.Write7BitEncodedInt(known);
            return;
        }
        var name = StateSchema.NameOf(type);
        if (StateSchema.Match.Find(name) != type) throw new NotSupportedException($"{name} ist kein Teil des Spielstands.");
        output.Write7BitEncodedInt(_types.Count);
        output.Write(name);
        _types.Add(type, _types.Count);
    }

    private void WriteFields(object value, Type type)
    {
        foreach (var field in StateSchema.Fields(type)) Write(field.GetValue(value), field.FieldType);
    }

    private void WritePlain(object value)
    {
        switch (value is Enum ? Convert.ChangeType(value, Enum.GetUnderlyingType(value.GetType())) : value)
        {
            case bool v: output.Write(v); break;
            case byte v: output.Write(v); break;
            case sbyte v: output.Write(v); break;
            case short v: output.Write(v); break;
            case ushort v: output.Write(v); break;
            case int v: output.Write(v); break;
            case uint v: output.Write(v); break;
            case long v: output.Write(v); break;
            case ulong v: output.Write(v); break;
            case float v: output.Write(v); break;
            case double v: output.Write(v); break;
            case char v: output.Write((ushort)v); break;
        }
    }

    /// <summary>The memory of an array of plain values, to copy it in one go.</summary>
    internal static Span<byte> BytesOf(Array array, Type element) =>
        MemoryMarshal.CreateSpan(ref MemoryMarshal.GetArrayDataReference(array), array.Length * SizeOf(element));

    internal static int SizeOf(Type plain) => Type.GetTypeCode(plain) switch
    {
        TypeCode.Boolean or TypeCode.Byte or TypeCode.SByte => 1,
        TypeCode.Int16 or TypeCode.UInt16 or TypeCode.Char => 2,
        TypeCode.Int32 or TypeCode.UInt32 or TypeCode.Single => 4,
        _ => 8,
    };
}

/// <summary>
/// Reads what <see cref="StateWriter"/> wrote. Where the object to fill already holds another
/// one, that is filled in turn, so that everything a constructor has set up stays in place.
/// </summary>
internal sealed class StateReader(BinaryReader input)
{
    private readonly List<object> _objects = [];
    private readonly HashSet<object> _filled = new(ReferenceEqualityComparer.Instance);
    private readonly List<Type> _types = [];

    public object? Read(Type declared, object? existing = null)
    {
        if (StateSchema.IsPlain(declared)) return ReadPlain(declared);
        if (declared == typeof(string)) return input.ReadBoolean() ? input.ReadString() : null;
        if (Nullable.GetUnderlyingType(declared) is { } underlying) return input.ReadBoolean() ? Read(underlying) : null;
        if (!declared.IsValueType) return ReadReference(existing);
        var value = RuntimeHelpers.GetUninitializedObject(declared);
        ReadFields(value, declared);
        return value;
    }

    private object? ReadReference(object? existing)
    {
        var number = input.Read7BitEncodedInt();
        if (number == 0) return null;
        if (number <= _objects.Count) return _objects[number - 1];
        if (number != _objects.Count + 1) throw new InvalidDataException("Verweis auf ein unbekanntes Objekt.");

        var type = ReadType();
        if (type.IsArray)
        {
            var element = type.GetElementType()!;
            var array = Array.CreateInstance(element, ReadCount(StateSchema.IsPlain(element) ? StateWriter.SizeOf(element) : 1));
            _objects.Add(array);
            if (StateSchema.IsPlain(element)) input.BaseStream.ReadExactly(StateWriter.BytesOf(array, element));
            else for (var i = 0; i < array.Length; i++) array.SetValue(Read(element), i);
            return array;
        }

        var target = existing?.GetType() == type && !_filled.Contains(existing) ? existing : Create(type);
        _filled.Add(target);
        _objects.Add(target);
        if (CollectionShape.Of(type) is { } shape)
        {
            var slots = new object?[ReadCount(1)];
            for (var i = 0; i < slots.Length; i++) slots[i] = Read(shape.Slots[i % shape.Slots.Length]);
            shape.Put(target, slots);
        }
        else
        {
            ReadFields(target, type);
        }
        return target;
    }

    private static object Create(Type type)
    {
        if (CollectionShape.Of(type) is not null) return Activator.CreateInstance(type)!;
        // No constructor runs, because every field is about to be read. The others start empty.
        var created = RuntimeHelpers.GetUninitializedObject(type);
        foreach (var field in StateSchema.AllFields(type).Where(field => field.IsDefined(typeof(NotSavedAttribute))))
            if (CollectionShape.Of(field.FieldType) is not null) field.SetValue(created, Activator.CreateInstance(field.FieldType));
        return created;
    }

    private Type ReadType()
    {
        var index = input.Read7BitEncodedInt();
        if (index < 0 || index > _types.Count) throw new InvalidDataException("Verweis auf einen unbekannten Typ.");
        if (index < _types.Count) return _types[index];
        var name = input.ReadString();
        _types.Add(StateSchema.Match.Find(name) ?? throw new InvalidDataException($"{name} ist kein Teil des Spielstands."));
        return _types[index];
    }

    private int ReadCount(int bytesEach)
    {
        var count = input.Read7BitEncodedInt();
        var left = input.BaseStream.Length - input.BaseStream.Position;
        // Entries take at least a byte, so a larger number can only come from a broken file.
        return count >= 0 && (long)count * bytesEach <= left ? count : throw new InvalidDataException("Unmögliche Länge.");
    }

    private void ReadFields(object target, Type type)
    {
        foreach (var field in StateSchema.Fields(type))
            field.SetValue(target, Read(field.FieldType, field.FieldType.IsValueType ? null : field.GetValue(target)));
    }

    private object ReadPlain(Type type)
    {
        object value = Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => input.ReadBoolean(),
            TypeCode.Byte => input.ReadByte(),
            TypeCode.SByte => input.ReadSByte(),
            TypeCode.Int16 => input.ReadInt16(),
            TypeCode.UInt16 => input.ReadUInt16(),
            TypeCode.Int32 => input.ReadInt32(),
            TypeCode.UInt32 => input.ReadUInt32(),
            TypeCode.Int64 => input.ReadInt64(),
            TypeCode.UInt64 => input.ReadUInt64(),
            TypeCode.Single => input.ReadSingle(),
            TypeCode.Double => input.ReadDouble(),
            _ => (char)input.ReadUInt16(),
        };
        return type.IsEnum ? Enum.ToObject(type, value) : value;
    }
}
