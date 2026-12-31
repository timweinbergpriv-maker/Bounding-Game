namespace Bounding.Net;

/// <summary>
/// Turns a snapshot into bytes and back. A snapshot is described by what differs from an
/// earlier one that the receiver is known to have (the baseline): a soldier who stands still
/// costs nothing, one who walks costs a few bytes. Without a baseline everything is sent.
/// </summary>
internal static class SnapshotCodec
{
    public const int MostSoldiers = 4096;
    public const int MostSquads = 1024;
    public const int MostSuspicions = 4096;
    public const int MostSmoke = 1024;
    public const int MostFlares = 64;
    public const int MostBridges = 256;
    public const int MostWorks = 8192;
    public const int MostWrecks = 8192;
    public const int MostMissions = 256;
    public const int MostEvents = 8192;
    private const int HighestNumber = 1 << 20;
    private const byte SameSmoke = 1;
    private const byte SameWorks = 2;
    private const byte SameWrecks = 4;
    private const byte SameAir = 8;
    private const byte SameVehicles = 16;
    private const byte SamePlanned = 32;

    /// <summary>The weather and the flares: both change rarely, and there is no bit left for each.</summary>
    private const byte SameSky = 64;
    private const byte SameBridges = 128;

    /// <summary>Room for eight ways of moving, the rest of the byte is the gesture: up to 32.</summary>
    private const int ActivityBits = 3;

    /// <summary>Whether he sits in a vehicle shares a byte with the stance.</summary>
    private const byte AboardBit = 128;
    private const byte DownBit = 64;
    private const byte StanceMask = 3;
    private const int RestShift = 2;
    private const byte RestMask = 7;

    [Flags]
    private enum SoldierPart : uint
    {
        Identity = 1,
        Place = 2,
        Facing = 4,
        Posture = 8,
        Wound = 16,
        Destination = 32,
        Mood = 64,
        Stamina = 128,
        Ammunition = 256,
        Doing = 512,
        All = 1023,
    }

    [Flags]
    private enum SquadPart : uint
    {
        Identity = 1,
        Formation = 2,
        Trouble = 4,
        Drill = 8,
        Way = 16,
        Plan = 32,
        Conduct = 64,
        Next = 128,
        All = 255,
    }

    /// <summary>Events must be those up to the tick of the snapshot, oldest first.</summary>
    public static void Write(ByteWriter writer, WireSnapshot snapshot, WireSnapshot? baseline, IReadOnlyList<WireEvent> events)
    {
        if (baseline is not null && baseline.Tick >= snapshot.Tick) throw new ArgumentException("A baseline must be older.");
        writer.UInt(snapshot.Tick);
        // The baseline as the number of ticks it lies back, 0 for none.
        writer.UInt(baseline is null ? 0 : snapshot.Tick - baseline.Tick);
        WriteChanges(writer, snapshot.Soldiers, baseline?.Soldiers ?? [], soldier => soldier.Id, WriteSoldier);
        WriteChanges(writer, snapshot.Squads, baseline?.Squads ?? [], squad => squad.Id, WriteSquad);

        // Suspected enemies carry no number to recognise them by, and they drift all the time.
        writer.UInt(snapshot.Suspicions.Length);
        foreach (var suspicion in snapshot.Suspicions)
        {
            writer.Byte(suspicion.Kind);
            writer.Fixed16(suspicion.X);
            writer.Fixed16(suspicion.Y);
            writer.Fixed16(suspicion.Uncertainty);
        }

        // Smoke stands unchanged for most of its time, and most of the time there is none.
        // Earthworks grow for a while and then stay as they are for the rest of the match.
        // Damaged houses and walls only change when something goes off.
        // They say in one byte whether they are as before.
        var isSameSmoke = baseline is not null && snapshot.Smoke.AsSpan().SequenceEqual(baseline.Smoke);
        var isSameWorks = baseline is not null && snapshot.Works.AsSpan().SequenceEqual(baseline.Works);
        var isSameWrecks = baseline is not null && snapshot.Wrecks.AsSpan().SequenceEqual(baseline.Wrecks);
        var isSameAir = baseline is not null && snapshot.Air.Equals(baseline.Air);
        var isSamePlanned = baseline is not null && snapshot.Planned.AsSpan().SequenceEqual(baseline.Planned);
        var isSameVehicles = baseline is not null && snapshot.Vehicles.AsSpan().SequenceEqual(baseline.Vehicles);
        var isSameSky = baseline is not null && snapshot.Flares.AsSpan().SequenceEqual(baseline.Flares) && snapshot.Weather == baseline.Weather;
        var isSameBridges = baseline is not null && snapshot.Bridges.AsSpan().SequenceEqual(baseline.Bridges);
        writer.Byte((byte)((isSameSmoke ? SameSmoke : 0) | (isSameWorks ? SameWorks : 0) | (isSameWrecks ? SameWrecks : 0)
            | (isSameAir ? SameAir : 0) | (isSameVehicles ? SameVehicles : 0) | (isSamePlanned ? SamePlanned : 0) | (isSameSky ? SameSky : 0) | (isSameBridges ? SameBridges : 0)));
        if (!isSameSmoke)
        {
            writer.UInt(snapshot.Smoke.Length);
            foreach (var cloud in snapshot.Smoke)
            {
                writer.Fixed16((ushort)cloud.X);
                writer.Fixed16((ushort)cloud.Y);
                writer.Fixed16((ushort)cloud.Z);
                writer.Fixed16(cloud.Radius);
                writer.Byte(cloud.Strength);
            }
        }

        if (!isSameSky)
        {
            writer.Byte(snapshot.Weather.Now);
            writer.Byte(snapshot.Weather.Next);
            writer.Byte(snapshot.Weather.Share);
            writer.UInt(snapshot.Flares.Length);
            foreach (var flare in snapshot.Flares)
            {
                writer.Fixed16((ushort)flare.X);
                writer.Fixed16((ushort)flare.Y);
                writer.Fixed16((ushort)flare.Z);
                writer.Byte(flare.Strength);
            }
        }
        if (!isSameBridges)
        {
            writer.UInt(snapshot.Bridges.Length);
            foreach (var work in snapshot.Bridges)
            {
                writer.UInt(work.Bridge);
                writer.Byte(work.Deed);
                writer.Byte(work.Progress);
                writer.Flag(work.IsIdle);
            }
        }
        if (!isSameWorks)
        {
            writer.UInt(snapshot.Works.Length);
            foreach (var work in snapshot.Works)
            {
                writer.Fixed16(work.X);
                writer.Fixed16(work.Z);
                writer.Byte(work.Kind);
                writer.Byte(work.Progress);
            }
        }
        if (!isSamePlanned)
        {
            writer.UInt(snapshot.Planned.Length);
            foreach (var work in snapshot.Planned)
            {
                writer.Fixed16(work.X);
                writer.Fixed16(work.Z);
                writer.Byte(work.Kind);
                writer.UInt(work.Plan);
                writer.Flag(work.IsIdle);
            }
        }
        if (!isSameWrecks)
        {
            writer.UInt(snapshot.Wrecks.Length);
            foreach (var wreck in snapshot.Wrecks)
            {
                writer.Fixed16(wreck.X);
                writer.Fixed16(wreck.Z);
                writer.Byte(wreck.Kind);
                writer.Byte(wreck.Damage);
            }
        }
        // Missions change when the player marks something or their state turns, which is rare.
        WriteChanges(writer, snapshot.Missions, baseline?.Missions ?? [], mission => mission.Id, WriteMission);
        WireOperation.Write(writer, snapshot.Operation, baseline?.Operation);
        if (!isSameAir) WireAir.Write(writer, snapshot.Air);
        if (!isSameVehicles) WireVehicles.Write(writer, snapshot.Vehicles);

        writer.UInt(events.Count);
        foreach (var simEvent in events)
        {
            writer.UInt(snapshot.Tick - simEvent.Tick);
            writer.Byte((byte)simEvent.Kind);
            writer.UInt(simEvent.Soldier + 1);
            if (simEvent.Kind is WireEventKind.Call or WireEventKind.Radio)
            {
                writer.UInt(simEvent.Text);
                if (simEvent.Kind == WireEventKind.Radio) writer.UInt(simEvent.ToSquad);
                continue;
            }
            writer.Byte(simEvent.Detail);
            if (simEvent.Kind == WireEventKind.News)
            {
                writer.Fixed16((ushort)simEvent.FromX);
                writer.Fixed16((ushort)simEvent.FromY);
                continue;
            }
            if (simEvent.Kind == WireEventKind.Casualty) continue;
            if (simEvent.Kind is WireEventKind.Shot or WireEventKind.Cannon) writer.Flag(simEvent.Hit);
            writer.Fixed16((ushort)simEvent.FromX);
            writer.Fixed16((ushort)simEvent.FromY);
            writer.Fixed16((ushort)simEvent.FromZ);
            if (simEvent.Kind is WireEventKind.Blast or WireEventKind.Armour or WireEventKind.Incoming) continue;
            writer.Fixed16((ushort)simEvent.ToX);
            writer.Fixed16((ushort)simEvent.ToY);
            writer.Fixed16((ushort)simEvent.ToZ);
            if (simEvent.Kind != WireEventKind.Thrown) continue;
            writer.Fixed16((ushort)simEvent.BlastX);
            writer.Fixed16((ushort)simEvent.BlastY);
            writer.Fixed16((ushort)simEvent.BlastZ);
        }
    }

    /// <summary>The tick of a snapshot and of its baseline (-1 for none), without reading the rest.</summary>
    public static (int Tick, int Baseline) Peek(ReadOnlySpan<byte> bytes)
    {
        var reader = new ByteReader(bytes);
        return Head(ref reader);
    }

    /// <summary>Reads a snapshot. The baseline must be the one that <see cref="Peek"/> names.</summary>
    public static WireSnapshot Read(ReadOnlySpan<byte> bytes, WireSnapshot? baseline, List<WireEvent> events)
    {
        var reader = new ByteReader(bytes);
        var (tick, baselineTick) = Head(ref reader);
        if (baselineTick != (baseline?.Tick ?? -1)) throw new WireException("Snapshot builds on another baseline.");

        var soldiers = ReadChanges(ref reader, baseline?.Soldiers ?? [], MostSoldiers, soldier => soldier.Id, ReadSoldier);
        var squads = ReadChanges(ref reader, baseline?.Squads ?? [], MostSquads, squad => squad.Id, ReadSquad);

        var suspicions = new WireSuspicion[reader.UInt(MostSuspicions)];
        for (var i = 0; i < suspicions.Length; i++)
            suspicions[i] = new WireSuspicion(reader.Byte(), reader.Fixed16(), reader.Fixed16(), reader.Fixed16());

        var same = reader.Byte();
        if (same != 0 && baseline is null) throw new WireException("As before, but there is no before.");

        var smoke = baseline?.Smoke ?? [];
        if ((same & SameSmoke) == 0)
        {
            smoke = new WireSmoke[reader.UInt(MostSmoke)];
            for (var i = 0; i < smoke.Length; i++)
                smoke[i] = new WireSmoke((short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(), reader.Fixed16(), reader.Byte());
        }

        var (flares, weather) = (baseline?.Flares ?? [], baseline?.Weather ?? default);
        if ((same & SameSky) == 0)
        {
            weather = new WireWeather(reader.Byte(), reader.Byte(), reader.Byte());
            flares = new WireFlare[reader.UInt(MostFlares)];
            for (var i = 0; i < flares.Length; i++)
                flares[i] = new WireFlare((short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(), reader.Byte());
        }
        var bridges = baseline?.Bridges ?? [];
        if ((same & SameBridges) == 0)
        {
            bridges = new WireBridge[reader.UInt(MostBridges)];
            for (var i = 0; i < bridges.Length; i++) bridges[i] = new WireBridge(reader.UInt(MostBridges), reader.Byte(), reader.Byte(), reader.Flag());
        }
        var works = baseline?.Works ?? [];
        if ((same & SameWorks) == 0)
        {
            works = new WireWork[reader.UInt(MostWorks)];
            for (var i = 0; i < works.Length; i++) works[i] = new WireWork(reader.Fixed16(), reader.Fixed16(), reader.Byte(), reader.Byte());
        }
        var planned = baseline?.Planned ?? [];
        if ((same & SamePlanned) == 0)
        {
            planned = new WirePlanned[reader.UInt(MostWorks)];
            for (var i = 0; i < planned.Length; i++) planned[i] = new WirePlanned(reader.Fixed16(), reader.Fixed16(), reader.Byte(), reader.UInt(HighestNumber), reader.Flag());
        }
        var wrecks = baseline?.Wrecks ?? [];
        if ((same & SameWrecks) == 0)
        {
            wrecks = new WireWreck[reader.UInt(MostWrecks)];
            for (var i = 0; i < wrecks.Length; i++) wrecks[i] = new WireWreck(reader.Fixed16(), reader.Fixed16(), reader.Byte(), reader.Byte());
        }

        var missions = ReadChanges(ref reader, baseline?.Missions ?? [], MostMissions, mission => mission.Id, ReadMission);
        var operation = WireOperation.Read(ref reader, baseline?.Operation);
        var air = (same & SameAir) != 0 ? baseline!.Air : WireAir.Read(ref reader);
        var vehicles = (same & SameVehicles) != 0 ? baseline!.Vehicles : WireVehicles.Read(ref reader);

        var count = reader.UInt(MostEvents);
        for (var i = 0; i < count; i++)
        {
            var age = reader.UInt(tick);
            var kind = (WireEventKind)reader.Byte();
            var soldier = reader.UInt(HighestNumber) - 1;
            if (kind is WireEventKind.Call or WireEventKind.Radio)
            {
                var text = reader.UInt(TextTable.Limit);
                var toSquad = kind == WireEventKind.Radio ? reader.UInt(HighestNumber) : 0;
                events.Add(new WireEvent(tick - age, kind, soldier, 0, false, 0, 0, 0, 0, 0, 0, text, toSquad));
                continue;
            }
            var detail = reader.Byte();
            events.Add(kind switch
            {
                WireEventKind.Shot or WireEventKind.Cannon => new WireEvent(tick - age, kind, soldier, detail, reader.Flag(),
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(),
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16()),
                WireEventKind.Casualty => new WireEvent(tick - age, kind, soldier, detail, false, 0, 0, 0, 0, 0, 0),
                WireEventKind.Grenade or WireEventKind.Rocket or WireEventKind.Mortar => new WireEvent(tick - age, kind, soldier, detail, false,
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(),
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16()),
                WireEventKind.Blast or WireEventKind.Armour or WireEventKind.Incoming => new WireEvent(tick - age, kind, soldier, detail, false,
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(), 0, 0, 0),
                WireEventKind.Thrown => new WireEvent(tick - age, kind, soldier, detail, false,
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(),
                    (short)reader.Fixed16(), (short)reader.Fixed16(), (short)reader.Fixed16(),
                    BlastX: (short)reader.Fixed16(), BlastY: (short)reader.Fixed16(), BlastZ: (short)reader.Fixed16()),
                WireEventKind.News => new WireEvent(tick - age, kind, soldier, detail, false,
                    (short)reader.Fixed16(), (short)reader.Fixed16(), 0, 0, 0, 0),
                _ => throw new WireException($"Unknown event {(byte)kind}."),
            });
        }
        reader.End();
        return new WireSnapshot(tick, soldiers, squads, suspicions, smoke, works, wrecks, missions, operation) { Air = air, Vehicles = vehicles, Planned = planned, Flares = flares, Weather = weather, Bridges = bridges };
    }

    private static (int Tick, int Baseline) Head(ref ByteReader reader)
    {
        var tick = reader.UInt(int.MaxValue - 1);
        var back = reader.UInt(tick + 1);
        return (tick, back == 0 ? -1 : tick - back);
    }

    private delegate void WriteItem<T>(ByteWriter writer, in T now, in T before, bool isNew);

    private delegate T ReadItem<T>(ref ByteReader reader, int number, in T before);

    /// <summary>
    /// Both lists are in the order of their numbers. Written are the items that are new or
    /// changed, each with its number as the gap to the one before, then the numbers that are gone.
    /// </summary>
    private static void WriteChanges<T>(ByteWriter writer, T[] now, T[] before, Func<T, int> number, WriteItem<T> write)
        where T : struct, IEquatable<T>
    {
        // Sizes are not known before the items are written, so they go to a side buffer first.
        var changes = Scratch.Changes;
        var gone = Scratch.Gone;
        changes.Clear();
        gone.Clear();
        int changed = 0, removed = 0, lastChanged = -1, lastGone = -1, old = 0;
        foreach (var item in now)
        {
            var id = number(item);
            for (; old < before.Length && number(before[old]) < id; old++) Remove(number(before[old]));
            var isNew = old == before.Length || number(before[old]) != id;
            var earlier = isNew ? default : before[old++];
            if (!isNew && item.Equals(earlier)) continue;
            changes.UInt(id - lastChanged - 1);
            write(changes, item, earlier, isNew);
            lastChanged = id;
            changed++;
        }
        for (; old < before.Length; old++) Remove(number(before[old]));

        writer.UInt(changed);
        writer.Bytes(changes.Written);
        writer.UInt(removed);
        writer.Bytes(gone.Written);

        void Remove(int id)
        {
            gone.UInt(id - lastGone - 1);
            lastGone = id;
            removed++;
        }
    }

    private static T[] ReadChanges<T>(ref ByteReader reader, T[] before, int most, Func<T, int> number, ReadItem<T> read)
        where T : struct
    {
        var changed = new List<T>();
        var count = reader.UInt(most);
        int last = -1, old = 0;
        for (var i = 0; i < count; i++)
        {
            var id = last + 1 + reader.UInt(HighestNumber);
            for (; old < before.Length && number(before[old]) < id; old++) { }
            var isNew = old == before.Length || number(before[old]) != id;
            changed.Add(read(ref reader, id, isNew ? default : before[old]));
            last = id;
        }

        var gone = new HashSet<int>();
        count = reader.UInt(most);
        last = -1;
        for (var i = 0; i < count; i++) gone.Add(last = last + 1 + reader.UInt(HighestNumber));

        // Merge what stays of the old list with the changes, in the order of the numbers.
        var result = new List<T>(before.Length + changed.Count);
        var next = 0;
        foreach (var item in before)
        {
            var id = number(item);
            for (; next < changed.Count && number(changed[next]) < id; next++) result.Add(changed[next]);
            if (next < changed.Count && number(changed[next]) == id) result.Add(changed[next++]);
            else if (!gone.Contains(id)) result.Add(item);
        }
        for (; next < changed.Count; next++) result.Add(changed[next]);
        if (result.Count > most) throw new WireException("Snapshot holds too much.");
        return [.. result];
    }

    private static void WriteSoldier(ByteWriter writer, in WireSoldier now, in WireSoldier before, bool isNew)
    {
        var parts = isNew ? SoldierPart.All : 0;
        if (now.SquadId != before.SquadId || now.Player != before.Player || now.Weapon != before.Weapon || now.Gear != before.Gear || now.IsOwn != before.IsOwn) parts |= SoldierPart.Identity;
        if (now.X != before.X || now.Y != before.Y) parts |= SoldierPart.Place;
        if (now.Facing != before.Facing) parts |= SoldierPart.Facing;
        if (now.Stance != before.Stance || now.Height != before.Height || now.Activity != before.Activity || now.Level != before.Level
            || now.Gesture != before.Gesture || now.IsAboard != before.IsAboard || now.IsDown != before.IsDown
            || now.Rest != before.Rest || now.RestHeight != before.RestHeight) parts |= SoldierPart.Posture;
        if (now.Wound != before.Wound) parts |= SoldierPart.Wound;
        if (now.DestinationX != before.DestinationX || now.DestinationY != before.DestinationY) parts |= SoldierPart.Destination;
        if (now.Pressure != before.Pressure || now.Spirit != before.Spirit || now.IsBleeding != before.IsBleeding || now.IsTended != before.IsTended || now.GoesUpstairs != before.GoesUpstairs || now.Experience != before.Experience) parts |= SoldierPart.Mood;
        if (now.Stamina != before.Stamina) parts |= SoldierPart.Stamina;
        if (now.Rounds != before.Rounds || now.SpareMagazines != before.SpareMagazines || now.GearLeft != before.GearLeft) parts |= SoldierPart.Ammunition;
        if (now.Doing != before.Doing || now.Action != before.Action) parts |= SoldierPart.Doing;
        // What an enemy does not show is never sent, also when he first comes into view.
        if (isNew && !now.IsOwn) parts &= ~(SoldierPart.Destination | SoldierPart.Mood | SoldierPart.Stamina | SoldierPart.Ammunition | SoldierPart.Doing);

        writer.UInt((uint)parts);
        if (parts.HasFlag(SoldierPart.Identity))
        {
            writer.UInt(now.SquadId);
            writer.Byte(now.Player);
            writer.Byte(now.Weapon);
            writer.Byte(now.Gear);
            writer.Flag(now.IsOwn);
        }
        if (parts.HasFlag(SoldierPart.Place))
        {
            // Steps since the baseline are small, so they fit in one byte each most of the time.
            writer.Int(now.X - before.X);
            writer.Int(now.Y - before.Y);
        }
        if (parts.HasFlag(SoldierPart.Facing)) writer.Int((short)(now.Facing - before.Facing));
        if (parts.HasFlag(SoldierPart.Posture))
        {
            // His stance, what his rifle lies on and two flags share a byte. Only a rifle laid on something has a height to tell.
            writer.Byte((byte)(now.Stance | now.Rest << RestShift | (now.IsAboard ? AboardBit : 0) | (now.IsDown ? DownBit : 0)));
            if (now.Rest != 0) writer.Byte(now.RestHeight);
            writer.Byte(now.Height);
            // How he moves and what his hands do share a byte.
            writer.Byte((byte)(now.Activity | now.Gesture << ActivityBits));
            writer.Byte(now.Level);
        }
        if (parts.HasFlag(SoldierPart.Wound)) writer.Byte(now.Wound);
        if (parts.HasFlag(SoldierPart.Destination))
        {
            writer.Int(now.DestinationX - before.DestinationX);
            writer.Int(now.DestinationY - before.DestinationY);
        }
        if (parts.HasFlag(SoldierPart.Mood))
        {
            writer.Byte(now.Pressure);
            writer.Byte(now.Spirit);
            writer.Flag(now.IsBleeding);
            writer.Flag(now.IsTended);
            writer.Flag(now.GoesUpstairs);
            writer.Byte(now.Experience);
        }
        if (parts.HasFlag(SoldierPart.Stamina)) writer.Byte(now.Stamina);
        if (parts.HasFlag(SoldierPart.Ammunition))
        {
            writer.Int(now.Rounds - before.Rounds);
            writer.Int(now.SpareMagazines - before.SpareMagazines);
            writer.Int(now.GearLeft - before.GearLeft);
        }
        if (parts.HasFlag(SoldierPart.Doing))
        {
            writer.UInt(now.Doing);
            writer.Byte(now.Action);
        }
    }

    private static WireSoldier ReadSoldier(ref ByteReader reader, int id, in WireSoldier before)
    {
        var parts = (SoldierPart)reader.UInt((int)SoldierPart.All);
        var soldier = before with { Id = id };
        if (parts.HasFlag(SoldierPart.Identity))
            soldier = soldier with { SquadId = reader.UInt(HighestNumber), Player = reader.Byte(), Weapon = reader.Byte(), Gear = reader.Byte(), IsOwn = reader.Flag() };
        if (parts.HasFlag(SoldierPart.Place))
            soldier = soldier with { X = Step(ref reader, before.X), Y = Step(ref reader, before.Y) };
        if (parts.HasFlag(SoldierPart.Facing)) soldier = soldier with { Facing = (ushort)(before.Facing + reader.Int()) };
        if (parts.HasFlag(SoldierPart.Posture))
        {
            var stance = reader.Byte();
            var rest = (byte)(stance >> RestShift & RestMask);
            var restHeight = rest != 0 ? reader.Byte() : (byte)0;
            byte height = reader.Byte(), doing = reader.Byte();
            soldier = soldier with
            {
                Stance = (byte)(stance & StanceMask), Rest = rest, RestHeight = restHeight, IsAboard = (stance & AboardBit) != 0, IsDown = (stance & DownBit) != 0, Height = height, Activity = (byte)(doing & ((1 << ActivityBits) - 1)), Gesture = (byte)(doing >> ActivityBits), Level = reader.Byte(),
            };
        }
        if (parts.HasFlag(SoldierPart.Wound)) soldier = soldier with { Wound = reader.Byte() };
        if (parts.HasFlag(SoldierPart.Destination))
            soldier = soldier with { DestinationX = Step(ref reader, before.DestinationX), DestinationY = Step(ref reader, before.DestinationY) };
        if (parts.HasFlag(SoldierPart.Mood))
            soldier = soldier with { Pressure = reader.Byte(), Spirit = reader.Byte(), IsBleeding = reader.Flag(), IsTended = reader.Flag(), GoesUpstairs = reader.Flag(), Experience = reader.Byte() };
        if (parts.HasFlag(SoldierPart.Stamina)) soldier = soldier with { Stamina = reader.Byte() };
        if (parts.HasFlag(SoldierPart.Ammunition))
            soldier = soldier with { Rounds = Count(ref reader, before.Rounds), SpareMagazines = Count(ref reader, before.SpareMagazines), GearLeft = Count(ref reader, before.GearLeft) };
        if (parts.HasFlag(SoldierPart.Doing)) soldier = soldier with { Doing = reader.UInt(TextTable.Limit), Action = reader.Byte() };
        return soldier;
    }

    private static void WriteSquad(ByteWriter writer, in WireSquad now, in WireSquad before, bool isNew)
    {
        var parts = isNew ? SquadPart.All : 0;
        if (now.Player != before.Player || now.Type != before.Type) parts |= SquadPart.Identity;
        if (now.Formation != before.Formation) parts |= SquadPart.Formation;
        if (now.Trouble != before.Trouble) parts |= SquadPart.Trouble;
        if (now.Drill != before.Drill) parts |= SquadPart.Drill;
        if (now.Conduct != before.Conduct) parts |= SquadPart.Conduct;
        if (!now.Next.Equals(before.Next)) parts |= SquadPart.Next;
        // The way is by far the longest part and changes less often than the rest of the plan.
        if (!now.Plan.Way.Equals(before.Plan.Way)) parts |= SquadPart.Way;
        if (now.Plan != before.Plan with { Way = now.Plan.Way }) parts |= SquadPart.Plan;
        // What an enemy squad means to do is never sent, also when it first comes into view.
        if (isNew && !now.Plan.Exists) parts &= ~(SquadPart.Way | SquadPart.Plan | SquadPart.Next);

        writer.UInt((uint)parts);
        if (parts.HasFlag(SquadPart.Identity))
        {
            writer.Byte(now.Player);
            writer.Byte(now.Type);
        }
        if (parts.HasFlag(SquadPart.Formation)) writer.Byte(now.Formation);
        if (parts.HasFlag(SquadPart.Trouble)) writer.UInt(now.Trouble);
        if (parts.HasFlag(SquadPart.Drill)) writer.Byte(now.Drill);
        if (parts.HasFlag(SquadPart.Conduct)) writer.Byte(now.Conduct);
        if (parts.HasFlag(SquadPart.Way))
        {
            writer.UInt(now.Plan.Way.Points.Length / 2);
            foreach (var point in now.Plan.Way.Points) writer.Fixed16(point);
        }
        if (parts.HasFlag(SquadPart.Plan)) WritePlan(writer, now.Plan);
        if (parts.HasFlag(SquadPart.Next)) WriteSteps(writer, now.Next.Values);
    }

    private static WireSquad ReadSquad(ref ByteReader reader, int id, in WireSquad before)
    {
        var parts = (SquadPart)reader.UInt((int)SquadPart.All);
        var squad = before with { Id = id };
        if (parts.HasFlag(SquadPart.Identity)) squad = squad with { Player = reader.Byte(), Type = reader.Byte() };
        if (parts.HasFlag(SquadPart.Formation)) squad = squad with { Formation = reader.Byte() };
        if (parts.HasFlag(SquadPart.Trouble)) squad = squad with { Trouble = reader.UInt(TextTable.Limit) };
        if (parts.HasFlag(SquadPart.Drill)) squad = squad with { Drill = reader.Byte() };
        if (parts.HasFlag(SquadPart.Conduct)) squad = squad with { Conduct = reader.Byte() };
        if (parts.HasFlag(SquadPart.Way))
        {
            var points = new ushort[2 * reader.UInt(WireRoute.MostPoints)];
            for (var i = 0; i < points.Length; i++) points[i] = reader.Fixed16();
            squad = squad with { Plan = squad.Plan with { Way = new WireRoute(points) } };
        }
        if (parts.HasFlag(SquadPart.Plan)) squad = squad with { Plan = ReadPlan(ref reader, squad.Plan.Way) };
        if (parts.HasFlag(SquadPart.Next)) squad = squad with { Next = ReadSteps(ref reader) };
        return squad;
    }

    /// <summary>A mission that has changed is written as a whole: it is small and seldom does.</summary>
    private static void WriteMission(ByteWriter writer, in WireMission now, in WireMission before, bool isNew)
    {
        writer.Byte(now.Kind);
        writer.UInt(now.Points.Points.Length / 2);
        foreach (var point in now.Points.Points) writer.Fixed16(point);
        writer.Fixed16(now.Radius);
        writer.Fixed16(now.Facing);
        writer.UInt(now.Status);
        var tasks = now.Tasks.Values;
        writer.UInt(tasks.Length / WireTasks.ValuesPerTask);
        for (var i = 0; i < tasks.Length; i += WireTasks.ValuesPerTask)
        {
            writer.UInt(tasks[i]);
            writer.Byte((byte)tasks[i + 1]);
            writer.Fixed16((ushort)tasks[i + 2]);
            writer.Fixed16((ushort)tasks[i + 3]);
        }
    }

    private static WireMission ReadMission(ref ByteReader reader, int id, in WireMission before)
    {
        var kind = reader.Byte();
        var points = new ushort[2 * reader.UInt(WireRoute.MostPoints)];
        for (var i = 0; i < points.Length; i++) points[i] = reader.Fixed16();
        var radius = reader.Fixed16();
        var facing = reader.Fixed16();
        var status = reader.UInt(TextTable.Limit);
        var tasks = new int[WireTasks.ValuesPerTask * reader.UInt(WireTasks.MostTasks)];
        for (var i = 0; i < tasks.Length; i += WireTasks.ValuesPerTask)
        {
            tasks[i] = reader.UInt(HighestNumber);
            tasks[i + 1] = reader.Byte();
            tasks[i + 2] = reader.Fixed16();
            tasks[i + 3] = reader.Fixed16();
        }
        return new WireMission(id, kind, new WireRoute(points), radius, facing, status, new WireTasks(tasks));
    }

    private static void WriteSteps(ByteWriter writer, ReadOnlySpan<int> values)
    {
        writer.UInt(values.Length / WireSteps.ValuesPerStep);
        for (var i = 0; i < values.Length; i += WireSteps.ValuesPerStep)
        {
            writer.Byte((byte)values[i]);
            writer.Byte((byte)values[i + 1]);
            WritePlace(writer, values[i + 2] != 0, (ushort)values[i + 3], (ushort)values[i + 4]);
        }
    }

    private static WireSteps ReadSteps(ref ByteReader reader)
    {
        var values = new int[WireSteps.ValuesPerStep * reader.UInt(WireSteps.MostSteps)];
        for (var i = 0; i < values.Length; i += WireSteps.ValuesPerStep)
        {
            (values[i], values[i + 1]) = (reader.Byte(), reader.Byte());
            if (!reader.Flag()) continue;
            (values[i + 2], values[i + 3], values[i + 4]) = (1, reader.Fixed16(), reader.Fixed16());
        }
        return new WireSteps(values);
    }

    private static void WritePlan(ByteWriter writer, in WirePlan plan)
    {
        writer.Flag(plan.Exists);
        if (!plan.Exists) return;
        writer.Byte(plan.Deed);
        writer.Byte(plan.Approach);
        writer.Fixed16(plan.Facing);
        WritePlace(writer, plan.HasAim, plan.AimX, plan.AimY);
        WritePlace(writer, plan.HasGoal, plan.GoalX, plan.GoalY);
    }

    private static WirePlan ReadPlan(ref ByteReader reader, WireRoute way)
    {
        if (!reader.Flag()) return new WirePlan { Way = way };
        var plan = new WirePlan { Exists = true, Deed = reader.Byte(), Approach = reader.Byte(), Facing = reader.Fixed16(), Way = way };
        if (reader.Flag()) plan = plan with { HasAim = true, AimX = reader.Fixed16(), AimY = reader.Fixed16() };
        if (reader.Flag()) plan = plan with { HasGoal = true, GoalX = reader.Fixed16(), GoalY = reader.Fixed16() };
        return plan;
    }

    private static void WritePlace(ByteWriter writer, bool exists, ushort x, ushort y)
    {
        writer.Flag(exists);
        if (!exists) return;
        writer.Fixed16(x);
        writer.Fixed16(y);
    }

    private static ushort Step(ref ByteReader reader, ushort before)
    {
        var value = before + reader.Int();
        return value is >= 0 and <= ushort.MaxValue ? (ushort)value : throw new WireException("Place outside the map.");
    }

    private static int Count(ref ByteReader reader, int before)
    {
        var value = (long)before + reader.Int();
        return value is >= 0 and <= HighestNumber ? (int)value : throw new WireException("Count out of range.");
    }

    /// <summary>Side buffers, one set per thread, so that writing a snapshot allocates nothing.</summary>
    private static class Scratch
    {
        [ThreadStatic] private static ByteWriter? _changes;
        [ThreadStatic] private static ByteWriter? _gone;

        public static ByteWriter Changes => _changes ??= new ByteWriter();
        public static ByteWriter Gone => _gone ??= new ByteWriter();
    }
}
