using Godot;
using Environment = Godot.Environment;

namespace Bounding.Game;

/// <summary>What is sharp: from so many metres on and up to so many, where 0 means without an end. Blur is how soft the rest gets.</summary>
public readonly record struct IntroLens(float Near, float Far, float Blur);

/// <summary>
/// What the picture of the intro has and the game does without, because it costs the graphics card too much there: haze in which the
/// low sun draws its rays, dust that floats in the light, and a lens that is not sharp everywhere.
/// </summary>
public partial class IntroAir(Camera3D camera, Environment air) : Node3D
{
    private const float Haze = 0.0035f;
    private const int Motes = 220;

    private readonly CameraAttributesPractical _lens = new();
    private CpuParticles3D _motes = null!;

    public override void _Ready()
    {
        air.VolumetricFogEnabled = true;
        air.VolumetricFogDensity = Haze;
        air.VolumetricFogAlbedo = new Color("dccbbb");
        air.VolumetricFogAnisotropy = 0.75f;
        air.VolumetricFogLength = 110;
        air.VolumetricFogDetailSpread = 1.4f;
        air.VolumetricFogAmbientInject = 0.15f;
        air.VolumetricFogSkyAffect = 0.35f;
        air.GlowEnabled = true;
        air.GlowIntensity = 0.5f;
        air.GlowBloom = 0.04f;
        AddChild(_motes = new CpuParticles3D
        {
            Amount = Motes,
            Lifetime = 7,
            Preprocess = 7,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(5, 1.8f, 6),
            Direction = new Vector3(1, 0.2f, 0.3f),
            Spread = 40,
            Gravity = Vector3.Zero,
            InitialVelocityMin = 0.08f,
            InitialVelocityMax = 0.3f,
            ScaleAmountMin = 0.004f,
            ScaleAmountMax = 0.011f,
            Color = new Color(1.6f, 1.15f, 0.75f, 0.5f),
            Mesh = FireEffects.Puff(isGlowing: true),
        });
    }

    /// <summary>The dust is where the camera is.</summary>
    public override void _Process(double delta)
    {
        _motes.GlobalPosition = camera.GlobalPosition - camera.GlobalBasis.Z * 6.5f;
        // From high above the ground is what counts.
        _motes.Visible = camera.GlobalPosition.Y < 12;
    }

    public void Focus(IntroLens? lens)
    {
        camera.Attributes = lens is null ? null : _lens;
        if (lens is not { } look) return;
        (_lens.DofBlurNearEnabled, _lens.DofBlurNearDistance, _lens.DofBlurNearTransition) = (look.Near > 0, look.Near, look.Near * 0.6f);
        (_lens.DofBlurFarEnabled, _lens.DofBlurFarDistance, _lens.DofBlurFarTransition) = (look.Far is > 0 and < 300, look.Far, look.Far * 1.2f);
        _lens.DofBlurAmount = look.Blur;
    }
}
