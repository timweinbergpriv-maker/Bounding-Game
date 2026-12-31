using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bounding.Sim;

public enum ObstacleMaterial : byte
{
    None,
    Foliage,
    Wood,
    Stone,
    Brick,
    Earth,
}

/// <summary>The snow speed is the share of his speed that a man keeps who wades through snow.</summary>
public sealed record MovementValues(
    Dictionary<Approach, float> Speeds, float CrawlSpeed, float TiredSpeed, float StoopedSpeed, float SnowSpeed, float PaceSpread, float Acceleration, float TurnRate, float WatchTurnRate, float PersonalSpace);

public sealed record FormationValues(float LineSpacing, float ColumnSpacing, float SquadGap);

/// <summary>
/// The leader has his hands free. The men after him, as many as Carriers, have the given weapon
/// and gear, all others a rifle. Sight is how many times as far they make out an enemy while they
/// keep still, with a scope and binoculars.
/// </summary>
public sealed record SquadValues(
    int Size, int Fireteams, SquadPart Part, WeaponType Weapon = WeaponType.Rifle, GearType Gear = GearType.None, int Carriers = 1, float Sight = 1, VehicleType? Vehicle = null, bool Thermal = false)
{
    /// <summary>Whether the man with this number has the weapon and the gear. Alone, he has everything.</summary>
    public bool IsCarrier(int number, int size) => number >= Math.Min(1, size - 1) && number <= Carriers;
}

/// <summary>
/// What an explosion does to a vehicle, as a share of what it stands, by the side it strikes. Within is
/// how close to the hull it has to go off.
/// </summary>
public sealed record ArmourValues(float Front, float Side, float Rear, float Within);

/// <summary>
/// Lengths in metres, speeds in metres per second, turning in degrees per second. Off the road it does OffRoad
/// of its speed. An explosion that is not listed does nothing to it. The escape chance is that of each man when it burns out.
/// The repair of a hull that is nearly gone takes the whole repair cost and time, a smaller damage its share.
/// </summary>
public sealed record VehicleValues(
    int Seats, float Length, float Width, float Height, float Speed, float ReverseSpeed, float OffRoad, float Acceleration, float TurnDegrees, float TurretDegrees,
    float HeardFrom, WeaponType Weapon, int SpareMagazines, float MovingDispersion, float EscapeChance,
    float MagazineCost, float MagazineSeconds, float RepairCost, float RepairSeconds, Dictionary<Explosive, ArmourValues> Hits, CannonValues? Cannon = null, AirDefenceValues? AirDefence = null);

/// <summary>
/// What a gun with a radar does against drones. Ranges in metres, the dispersion in metres at a thousand metres. A shell that goes off
/// within the burst radius brings one down. The last shells, as many as the reserve, are not fired at the ground without an order.
/// </summary>
public sealed record AirDefenceValues(float RadarRange, float FireRange, float Dispersion, float BurstRadius, float PauseSeconds, int Reserve);

/// <summary>
/// The gun of a vehicle. Dispersion is in metres at a thousand metres, the clearance is how far own men
/// have to be from the target. A place it is told to bombard gets so many shells.
/// An automatic gun fires so many at one go before it has to pause for the time of reloading, and at single men as well.
/// Over men in the open a shell goes off by its fuse, with this scatter in metres.
/// </summary>
public sealed record CannonValues(
    float ShortestRange, float Range, float Speed, float Dispersion, float ReloadSeconds, float OwnMenClearance, float MostUncertain, int ShellsOrdered, float FuseScatter,
    GearType Gear = GearType.Cannon, Explosive Shell = Explosive.TankShell, int Burst = 1, float SecondsPerShell = 0)
{
    public bool IsAutomatic => Burst > 1;

    /// <summary>The gun of that kind, whichever vehicle it is built into.</summary>
    public static CannonValues? Of(GearType gear) => Balance.Default.Vehicles.Values.Select(vehicle => vehicle.Cannon).FirstOrDefault(cannon => cannon?.Gear == gear);
}

/// <summary>Supply is how often a full load can be used, such as the number of rockets. Cost is what one of them takes from the stores.</summary>
public sealed record GearValues(int Supply, float Cost, float RefillSeconds);

/// <summary>
/// The light mortar. The first bomb falls within the scatter; as long as somebody watches, each
/// further one within the corrected share of that. By itself the crew fires at what is known this
/// closely and freshly, and only when all enemies within the group radius are worth it together:
/// one man counts one, a machine gun two.
/// </summary>
public sealed record MortarValues(
    float ShortestRange, float Range, float FlightSeconds, float LongerSeconds, float SetUpSeconds, float SecondsBetweenBombs,
    float PauseSeconds, int BombsPerMission, int BombsOrdered, float Scatter, float LeastScatter, float Correction, float SpotterRange,
    float OwnMenClearance, float WhistleSeconds, float WhistleRange, float MostUncertain, float FreshSeconds, float GroupRadius, float LeastWorth);

/// <summary>
/// What one call for fire costs, how many shells come for it, and within how many metres of where the guns are laid they fall.
/// The guns take the next call after the ready seconds, or after those of all calls when there are none here.
/// </summary>
public sealed record FireCallValues(float Cost, int Shells, float Scatter, float? ReadySeconds = null);

/// <summary>
/// A flare that sinks on its parachute. It lights the ground up to the radius, all of it within the bright radius. Darkness left
/// is the share of the darkness that stays there, height where it goes off and where it goes out.
/// </summary>
public sealed record FlareValues(float Seconds, float Radius, float BrightRadius, float DarknessLeft, float Height, float LowestHeight);

/// <summary>
/// The guns off the map. The first shell misses by up to the first error; whoever watches brings the error down to
/// the corrected share of it, until it is good enough or the most ranging shells are fired. They break off when own
/// men stay within the clearance for the hold seconds.
/// </summary>
public sealed record ArtilleryValues(
    Dictionary<FireKind, FireCallValues> Calls, float FirstReadySeconds, float ReadySeconds, float PrepareSeconds, float FlightSeconds,
    float CorrectSeconds, float SecondsBetweenShells, float FirstError, float RangingScatter, float Correction, float GoodEnough, int MostRangingShells,
    float SpotterRange, float OwnMenClearance, float HoldSeconds, float WhistleSeconds, float WhistleRange, FlareValues Flare);

/// <summary>
/// The launcher on the shoulder. Dispersion is in metres at a thousand metres, the clearance is
/// how far own men have to be from the target. He fires only at what is known this closely.
/// </summary>
public sealed record LauncherValues(
    float ShortestRange, float Range, float Speed, float Dispersion, float AimSeconds, float ReloadSeconds, float AimHeight,
    float OwnMenClearance, float MostUncertain);

/// <summary>What stands on a cell. Concealment hides (0 to 1), height and material stop bullets.</summary>
public sealed record TerrainValues(
    bool Passable, int PathCost, float Speed, float Height, ObstacleMaterial Material, float Concealment);

/// <summary>Heights in metres. Eye heights are the steps in which a soldier can raise himself to look or shoot.</summary>
public sealed record PostureValues(
    float[] EyeHeights, Dictionary<Stance, float> StanceEyeHeights, float CrouchEyeHeight, float Headroom, float BodyRadius,
    Dictionary<Stance, float> Dispersion);

/// <summary>
/// When a squad sends for ammunition, below which share of its full load, how far the runner goes, and that no enemy may be known
/// so close to the place. Load in kilograms. FillSeconds is how long a man takes to put loose rounds into a magazine.
/// </summary>
public sealed record AmmunitionValues(
    float FetchBelow, float FetchRange, float EnemyRange, float QuietSeconds, float Load, float Speed, float DumpRange, float FillSeconds);

/// <summary>Dispersion is the standard deviation in thousandths of the distance.</summary>
public sealed record WeaponValues(
    int Magazine, int SpareMagazines, float MagazineWeight, float ReloadSeconds, int RoundsPerBurst, float SecondsPerRound,
    float SecondsBetweenBursts, float Dispersion, float Range, float Suppression, float HalfDistance);

public sealed record PerceptionValues(
    [property: JsonPropertyName("secondsAt100Metres")] float SecondsAt100Metres,
    float DistanceExponent, float Range, Dictionary<Stance, float> Stance,
    float Running, float Walking, float Still, float SectorDegrees, float OutsideSector,
    Dictionary<Pressure, float> Pressure, float MuzzleFlash, float MuzzleFlashSeconds,
    float HearRunning, float HearWalking, float ShotBearingDegrees, float ShotDistanceError,
    float UncertaintyGrowth, float MaxUncertainty, float ForgetSeconds, float ForgetMachineGunSeconds,
    float CallRange, float CallRangeInCombat, float CallSeconds, float SignalRange, float RadioSeconds,
    float AllRoundRange, float Behind, float SmokeSight, float InShadow,
    float VehicleRange, float VehicleSize);

/// <summary>
/// How well a soldier keeps track of an enemy he has lost sight of. Growth is in metres per
/// second for an enemy last seen staying where he was; a shot from the remembered place brings
/// the uncertainty back down to <see cref="ShotConfirmsWithin"/>.
/// </summary>
public sealed record TrackingValues(float SettledGrowth, float LookingAtHisPlace, float ShotConfirmsWithin);

/// <summary>
/// What the time of day does. Sight is the distance in metres at which a man can no longer be made out with the naked eye,
/// thermal sight the same through a thermal sight; without a number the light does not limit it.
/// </summary>
public sealed record DaylightValues(float Hearing, float? Sight = null, float? ThermalSight = null);

/// <summary>What rain, fog, snow or sand in the air do. This sight also holds for thermal sights and muzzle flashes.</summary>
public sealed record WeatherValues(float Hearing, float ShotError, float? Sight = null, bool GroundsDrones = false);

/// <summary>
/// How the weather changes, all in seconds: the least and the longest time until the first change, that clear weather lasts and that bad
/// weather lasts, how long before it is seen to come, and how long it takes to turn. ClearsUp is how often bad weather is followed by clear.
/// </summary>
public sealed record WeatherCourseValues(float[] FirstAfter, float[] ClearSeconds, float[] BadSeconds, float ForecastSeconds, float TurnSeconds, float ClearsUp);

public sealed record ConditionRules(Dictionary<Daylight, DaylightValues> Daylight, Dictionary<Weather, WeatherValues> Weather, WeatherCourseValues Course);

public sealed record SuppressionValues(
    float Exponent, float BehindCover, float BehindWalls, float AtOpening, float Alone, float NearLeader,
    float Decay, float FastDecay, float FastDecayAfterSeconds, Dictionary<Pressure, float> Dispersion);

public sealed record MoraleValues(
    float Start, float ComradeWounded, float ComradeKilled, float LeaderLost, float Flanked, float FlankedSeconds,
    float AlonePerSecond, float HelplessPerSecond, float HelplessAfterSeconds, float EnemyDown,
    float RecoveryPerSecond, float RecoveryAfterSeconds, float Rallied, float CapPerDead, float LowestCap,
    float Wavering, float Broken, float Hysteresis);

/// <summary>
/// Factors on what near shots do to a man, on his morale, on how soon he notices something and on his aim.
/// After so many seconds in a fight he counts as one step more experienced; 0 for the last step.
/// </summary>
public sealed record ExperienceValues(float Nerves, float Courage, float Attention, float Dispersion,
    [field: IfMissing(0f)] float FightSeconds = 0);

/// <summary>
/// What a man's breath is worth: <paramref name="Run"/>, <paramref name="Walk"/>, <paramref name="Crawl"/> and <paramref name="Rest"/>
/// are points a second. Below <paramref name="Tired"/> he is out of breath, and stays so until he is back at <paramref name="Fresh"/>.
/// </summary>
public sealed record StaminaValues(float Run, float Walk, float Crawl, float Rest, float Tired, float Fresh, float TiredDispersion);

public sealed record WoundValues(
    Dictionary<BodyPart, Dictionary<Wound, float>> Chances, float[] SevereDeathSeconds, float[] CriticalDeathSeconds,
    float SelfAidSeconds, float ComradeAidSeconds, float MedicAidSeconds, float LightAidSeconds, float MedicTreatSeconds, float DragSpeed, float LightSpeed, float LightDispersion, float SevereDispersion);

/// <summary>
/// The aid station of an operation and its stretchers. Tent range is how close to the tent a wounded
/// man has to lie to be treated, as many at a time as there are beds. Haul speed is that of a
/// single man who drags another one all the way.
/// </summary>
public sealed record MedicalValues(
    float TentRange, int Beds, Dictionary<Wound, float> TreatSeconds, int StretchersPerStation, float RestockSeconds,
    float StretcherSpeed, float HaulSpeed, float LoadSeconds, float FetchRange);

public sealed record SmokeValues(float Radius, float GrowSeconds, float Seconds, float ThrowRange, int GrenadesPerMan);

/// <summary>
/// Shooting on the way. Dispersions multiply that of the stance; a halt from a walk has none on top.
/// </summary>
public sealed record MovingFireValues(
    float CloseRange, float CloseSpeed, float MoveDispersion, float SnapSeconds, float HaltSeconds,
    float RunHaltSeconds, float RunHaltDispersion, float RunHaltEverySeconds, float ReloadFactor);

/// <summary>
/// Hand grenades. The chance to be hit halves every <see cref="HalfRadius"/> metres squared
/// away from the burst; beyond <see cref="Radius"/> nobody is hit. Within a share of that radius it also
/// knocks down whoever comes off alive. The force of a blast runs from 0 to 3, and says how long he stays down.
/// </summary>
public sealed record GrenadeValues(
    int PerMan, float ThrowRange, float FuseSeconds, float Speed, float Scatter, float ChanceAtCentre, float HalfRadius,
    float Radius, float ProneShare, float IndoorsFactor, float Suppression, float NoticeChance, float SafeDistance,
    float KnocksDownWithin, float SurvivorThrow, float LeastForce, float ForcePerMetre, float DownSeconds, float DownPerForce, float RisingSeconds,
    float WindowRange, float WindowChanceNear, float WindowChanceFar);

/// <summary>
/// Depths in metres, and the seconds one man works on one metre of each. An obstacle ordered at a
/// point gets as long as the obstacle line. The mine values are how fast a man walks past a known
/// one, as a share of his speed, and from how far mines are found.
/// </summary>
public sealed record WorkValues(
    float FoxholeDepth, float FoxholeSeconds, float TrenchDepth, float TrenchSeconds, float SandbagSeconds, float EngineerSpeed,
    float RestSeconds, int LongestLine, float MineCareSpeed, float MineFoundByEngineers, float MineFoundAfterBlast,
    float PowerThatBlowsMines, float ClearRadius, float PowerThatBreaksRoofs,
    float NestReach, float NestStopsBullet, float NestStopsSplinter, float NestSteadiness, float NetRadius, float NetHeight, float NetCatches, float NetTears, float NetView,
    float PowerThatBreaksDugouts, float DugoutReach, float ShelterRange, float ShelterSeconds, float ShelterAlarmRange, float ShelterEnemyRange, int OpenWayCost, int PositionFront, float PositionAtOutpost,
    Dictionary<WorkKind, EngineeringValues> Engineering);

/// <summary>
/// One piece of what engineers build: metres of the whole line when a single point is ordered and from one piece to the next, seconds one man would take without the
/// practice of an engineer to put it up and to take it away, and what it takes from the stores.
/// </summary>
public sealed record EngineeringValues(float Line, float Spacing, float Seconds, float ClearSeconds, float Cost);

/// <summary>
/// Seconds a full crew of engineers takes to place the charges on a bridge and to mend one, and what that takes from the stores. They
/// stand within the work range of its end, and the own men have to be so many metres away before it goes up. A click this close means the bridge.
/// </summary>
public sealed record BridgeValues(float ChargeSeconds, float ChargeCost, float MendSeconds, float MendCost, int FullCrew, float WorkRange, float ClearMetres, float CallRange);

/// <summary>
/// The power at the burst falls to nothing at the radius. Reach multiplies the distances at
/// which a hand grenade hits, stuns and suppresses men. Throw is how many metres a man flies who stood right beside it.
/// </summary>
public sealed record ChargeValues(float Power, float Radius, float Reach, float WrecksLorry, float Throw);

/// <summary>
/// Toughness is the power that breaks one cell, summed up over all hits. What is not listed
/// cannot be destroyed. A house stands until it has taken its strength for every metre of its
/// outer walls. Buried is what happens to men inside when it falls in.
/// </summary>
public sealed record DestructionValues(
    Dictionary<Terrain, float> Toughness, float HouseStrength, Dictionary<Explosive, ChargeValues> Charges, Dictionary<Wound, float> Buried);

/// <summary>One kind of drone. Speeds in metres per second, the altitude above the ground, the size as the radius a bullet has to pass within.</summary>
public sealed record DroneValues(
    float Speed, float Altitude, float FlightSeconds, float Range, float HeardFrom, float Size, int Stock, float Cost);

/// <summary>
/// Drones and what helps against them. Distances and flight times are squeezed to the size of
/// the maps. The hit chance is that against a man in the open who does not run.
/// </summary>
public sealed record DroneRules(
    Dictionary<DroneKind, DroneValues> Kinds, float LaunchSeconds, float BatterySeconds, float SecondsBetweenStrikes,
    float ViewRadius, float NoticeSeconds, float ReportError, float HitChance, float DudChance, float CrashBurstChance,
    float AlarmRange, float FireRange, float FireDispersion, int FireRounds, float FirePause, float RefillSeconds,
    float JammerRadius, float JammerSeconds, float BearingError);

/// <summary>Limits within which a squad leader decides. The detour is a multiple of the direct way.</summary>
public sealed record TacticsValues(
    float CertainContact, float ContactRange, float BreakAwayMorale, float SeenMetres, Dictionary<Freedom, float> DetourShare,
    float StalledSeconds, float DeputySeconds, float PinnedDeputySeconds, float NextManSeconds, float FollowingTeamGap);

public sealed record DecisionValues(
    float RoleBonus, float DirectBonus, float RunningBonus, float TieMargin, float CoverAdvantage,
    Dictionary<Freedom, float> CoverRadius, float CoverRadiusUnderFire,
    float CloseFightRange, float CloseFightBonus, float CloseFightPause, float FleeRange,
    Dictionary<ActionKind, float> Scores);

/// <summary>What a building of a base costs, how long a full crew of engineers works on it, and its size in cells.</summary>
/// <param name="Seconds">How long engineers take to build it, or to make it whole again from the ground up.</param>
/// <param name="Strength">How much an explosion has to bring to destroy it, as with the houses: for every metre of wall.</param>
public sealed record StructureValues(float Cost, float Seconds, int Width, int Depth, float Height, float Strength);

/// <summary>
/// Men for squads that have lost some. They come with the lorry from the edge of the map, so many
/// at most on each. What one of them costs depends on his squad, see <see cref="RecruitValues"/>.
/// </summary>
public sealed record ReplacementValues(int PerLorry);

/// <summary>What a new squad costs, how long it takes to arrive, and which building it comes from.</summary>
/// <param name="RiflesPer">The computer player sends for one such squad for every so many squads of riflemen. 0 leaves it out of that.</param>
/// <param name="Replacement">What one new man for such a squad costs: about four fifths of his share of a new squad, without the rockets, bombs and drones it brings along. Crews of vehicles get none.</param>
public sealed record RecruitValues(float Cost, float Seconds, StructureKind From, int RiflesPer = 0, float Replacement = 0);

/// <summary>How large the armies of an operation become.</summary>
/// <param name="StartMen">How many men a side may have without any site.</param>
/// <param name="MenPerSite">How many more each linked site allows.</param>
/// <param name="StartRifles">How many squads of riflemen are there from the start.</param>
/// <param name="Supply">By how much more supply there is than usual, from the start and with every lorry, so that a larger army can be raised in the same time.</param>
public sealed record ForceValues(int StartMen, int MenPerSite, int StartRifles, float Supply);

/// <summary>
/// How a computer player of one level plays. It does nothing before the start seconds are over, thinks and sends for something new only every so many seconds. The first
/// squads of riflemen come before its armoury. Hurries: its squads run to places as long as no enemy is known there.
/// Fortifies: its engineers put up nests, wire and mines at the places it holds. On every level they clear those of the enemy.
/// It never has more than MostFighters squads that fight, and vehicles only once it has enough others.
/// Storms: it goes for a defended site with gathered force instead of squad by squad, and sends for a mortar early for that.
/// Rides: its carriers bring squads to the front. UsesGround: its squads hold places from houses, its engineers dig in front of its outposts, and its crews with rockets lie in wait beside the road.
/// </summary>
public sealed record OpponentValues(float StartSeconds, float ThinkSeconds, float SecondsBetweenSquads, int FirstRifles, bool Hurries, int MostFighters, bool Storms, bool Rides, bool Fortifies = true, bool UsesGround = false);

/// <summary>
/// The rules of an operation. No side has more than MostMen, however many sites it holds. Supply comes in per minute; a site counts by the houses around it;
/// a road is closed for a while after an enemy stood within the block range. Every so many seconds
/// a lorry sets out with what has come together; an enemy who stands at it alone for the ambush seconds takes its load.
/// Explosions wear the buildings down. A base keeps BaseLeft of itself whatever hits it, and a hit that
/// would level it burns BaseBurns of the supply in store. How it is won is up to the players, see <see cref="VictoryRules"/>:
/// a side starts with Support and never has more; whoever is ahead wins back SupportRegain of what the other one loses. A side
/// without its base is beaten once no more than LastMen of it can fight.
/// </summary>
/// <summary>
/// A forward base. It has to stand within RoadRange of a road and Spacing away from the main base
/// and from the other ones of its side, of which there may be Most. Lorries bring it up to Stock
/// in loads of Load, as long as the side keeps Reserve at home. Whoever stands within Range of it
/// is supplied from its stock. An enemy alone within FallRange for FallSeconds takes it.
/// </summary>
public sealed record OutpostValues(
    float RoadRange, float Spacing, int Most, float Stock, float Load, float Reserve, float Range, float FallRange, float FallSeconds);

public sealed record OperationValues(
    float StartSupply, float BaseInflow, Dictionary<SiteKind, float> SiteInflow, Dictionary<ForceSize, ForceValues> Forces, int MostMen,
    float BuildRadius, float WorkRange, int FullCrew, int QueueLength,
    Dictionary<StructureKind, StructureValues> Structures, Dictionary<SquadType, RecruitValues> Squads,
    Dictionary<SiteKind, float> SiteRadius, int VillageHouses, int TownHouses, float HouseRange,
    float CaptureSeconds, int FullCaptureCrew, float FadeSeconds, float KnowRange,
    float BlockRange, float BlockSeconds, float TruckSeconds, int TruckSites, float TruckSpeed, float AmbushRange, float AmbushSeconds,
    float BaseLeft, float BaseBurns, float HitNewsSeconds, float UnloadSeconds,
    OutpostValues Outpost, float MagazineCost, float MagazineSeconds, ReplacementValues Replacements,
    float RefillRange, float BaseRadius, float Support, float SupportRegain, int LastMen);

/// <summary>One kind of squad among the attackers of a defence: from which wave on it comes, what it counts of the worth of a wave, its share, and how many there may be in one.</summary>
public sealed record AttackerValues(int From, float Worth, float Share, int Most = 99);

/// <summary>
/// A defence against waves. The worth of a wave is about the number of its men; it grows with every wave. A wave is beaten
/// when no more than the broken share of it is left. One that lasts longer than the longest seconds, not counting its way
/// to the position, is joined by the next. For every wave beaten off a lorry with extra supply sets out.
/// The strengths multiply the worth of every wave. It is lost when attackers have stood alone at the base for BaseFallSeconds.
/// </summary>
public sealed record DefenceValues(
    float BaseFallSeconds,
    float StartSupply, int StartMen, SquadType[] Garrison, float FirstLullSeconds, float LullSeconds, float LongestSeconds, float BrokenShare,
    float SupplyPerWave, float FirstWorth, float WorthPerWave, float MostWorth, int SecondAxisFrom,
    int ObstaclesForEngineers, float EngineerWorth,
    Dictionary<BotLevel, float> Strengths, Dictionary<SquadType, AttackerValues> Attackers);

/// <summary>All tunable numbers, read from Data/balance.json.</summary>
public sealed record Balance(
    MovementValues Movement, AmmunitionValues Ammunition,
    FormationValues Formations,
    Dictionary<SquadType, SquadValues> Squads,
    Dictionary<GearType, GearValues> Gear,
    Dictionary<VehicleType, VehicleValues> Vehicles,
    PostureValues Postures,
    Dictionary<WeaponType, WeaponValues> Weapons,
    PerceptionValues Perception,
    ConditionRules Conditions,
    TrackingValues Tracking,
    SuppressionValues Suppression,
    MoraleValues Morale,
    Dictionary<Experience, ExperienceValues> Experience,
    StaminaValues Stamina,
    WoundValues Wounds,
    DecisionValues Decisions,
    MedicalValues Medical,
    SmokeValues Smoke,
    MovingFireValues MovingFire,
    GrenadeValues Grenades,
    LauncherValues Launcher,
    MortarValues Mortar,
    ArtilleryValues Artillery,
    WorkValues Works,
    DestructionValues Destruction,
    BridgeValues Bridges,
    TacticsValues Tactics,
    DroneRules Drones,
    OperationValues Operation,
    Dictionary<BotLevel, OpponentValues> Opponents,
    DefenceValues Defence,
    Dictionary<Terrain, TerrainValues> Terrain)
{
    public static Balance Default { get; } = Load();

    private static Balance Load()
    {
        using var stream = typeof(Balance).Assembly.GetManifestResourceStream("balance.json")
            ?? throw new InvalidOperationException("balance.json is not embedded.");
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            RespectRequiredConstructorParameters = true,
            Converters = { new JsonStringEnumConverter() },
        };
        return JsonSerializer.Deserialize<Balance>(stream, options)
            ?? throw new JsonException("balance.json is empty.");
    }
}
