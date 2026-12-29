using Godot;

namespace Bounding.Game;

/// <summary>The few materials the world is made of. All share one noise texture.</summary>
public static class WorldMaterials
{
    private static ImageTexture? _noise;

    private static ImageTexture Noise => _noise ??= CreateNoise();

    /// <param name="openToSky">From 0 to 1, how much snow or rain it catches. Only for what stands outside and stays there.</param>
    public static ShaderMaterial Surface(float grain = 0.25f, float grainMetres = 1.5f, float roughness = 0.92f, float openToSky = 0) =>
        Surface("surface", grain, grainMetres, roughness, openToSky);

    /// <summary>For trees, which give way in front of the camera.</summary>
    public static ShaderMaterial Branches() => Surface("branches", 0.5f, 0.5f, 0.92f, openToSky: 0.75f);

    private static ShaderMaterial Surface(string shader, float grain, float grainMetres, float roughness, float openToSky)
    {
        var material = Load(shader);
        material.SetShaderParameter("grain", grain);
        material.SetShaderParameter("grain_metres", grainMetres);
        material.SetShaderParameter("roughness", roughness);
        material.SetShaderParameter("open_to_sky", openToSky);
        return material;
    }

    /// <summary>Damage is the share of the wall where the bricks show, from 0 to 1.</summary>
    public static ShaderMaterial Plaster(float damage, float seed)
    {
        var material = Load("plaster");
        material.SetShaderParameter("damage", 0.2f + damage * 0.5f);
        material.SetShaderParameter("seed", seed);
        material.SetShaderParameter("photo", Photo("plaster"));
        return material;
    }

    /// <summary>Laid over a material: burnt patches, more of them the higher the damage from 0 to 1.</summary>
    public static ShaderMaterial Scorch() => Load("scorch");

    public static ShaderMaterial Grass() => Load("grass");

    public static ShaderMaterial Water() => Load("water");

    public static ShaderMaterial Smoke() => Load("smoke");

    /// <summary>The steel of a vehicle. High up on it there is less mud than close to the road.</summary>
    public static ShaderMaterial Vehicle(bool isHigh)
    {
        var material = Surface("vehicle", 0.3f, 2.2f, 0.78f, openToSky: 0);
        material.SetShaderParameter("low_part", isHigh ? 0f : 1f);
        return material;
    }

    /// <summary>Tiles and the like: under snow they carry one cover.</summary>
    public static ShaderMaterial Tiles(float grain, float grainMetres, float roughness, float openToSky)
    {
        var material = Surface(grain, grainMetres, roughness, openToSky);
        material.SetShaderParameter("covered", 0.94f);
        return material;
    }

    /// <summary>The way towards the sun, and how much it tells the light side of smoke from the dark one, from 0 to 1.</summary>
    public static void SetSun(Vector3 towards, float share)
    {
        RenderingServer.GlobalShaderParameterSet("sunward", towards);
        RenderingServer.GlobalShaderParameterSet("sunlit", share);
    }

    public static ShaderMaterial Leaves(Texture2D twig)
    {
        var material = Load("leaves");
        material.SetShaderParameter("twig", twig);
        return material;
    }

    /// <summary>One point for two metres of the map. Where it is white, the crowns of the trees let the player look through.</summary>
    public static void OpenAbove(Texture2D men) => RenderingServer.GlobalShaderParameterSet("men", men);

    /// <summary>One point per cell of the map. Where it is white, the ground and its grass are not drawn.</summary>
    public static void LeaveOut(Texture2D pits) => RenderingServer.GlobalShaderParameterSet("pits", pits);

    /// <summary>What the weather does to everything outside, from 0 to 1, and how light smoke and dust are.</summary>
    public static void SetWeather(float snow, float wet, float brightness)
    {
        Brightness = brightness;
        RenderingServer.GlobalShaderParameterSet("snow", snow);
        RenderingServer.GlobalShaderParameterSet("wet", wet);
        RenderingServer.GlobalShaderParameterSet("brightness", brightness);
    }

    /// <summary>For what is drawn without light, such as dust: 1 by day, less in the dark.</summary>
    public static float Brightness { get; private set; } = 1;

    public static ShaderMaterial Precipitation() => Load("precipitation");

    public static ShaderMaterial Ground(Texture2D cover, Vector2 mapSize)
    {
        var material = Load("ground");
        material.SetShaderParameter("cover", cover);
        material.SetShaderParameter("map_size", mapSize);
        foreach (var name in new[] { "grass", "earth" })
        {
            material.SetShaderParameter($"{name}_photo", Photo(name));
            material.SetShaderParameter($"{name}_bumps", Photo($"{name}_normal"));
        }
        return material;
    }

    /// <summary>Cloth and gear of a soldier in the colour of his side.</summary>
    public static ShaderMaterial Uniform(Color cloth)
    {
        var material = Load("uniform");
        material.SetShaderParameter("base", GD.Load<Texture2D>("res://models/soldier_Image_0.jpg"));
        material.SetShaderParameter("bumps", GD.Load<Texture2D>("res://models/soldier_Image_2.png"));
        material.SetShaderParameter("cloth", cloth);
        return material;
    }

    /// <summary>A photograph of a surface. Where they come from is told in world/photos/QUELLEN.md.</summary>
    private static Texture2D Photo(string name) => GD.Load<Texture2D>($"res://world/photos/{name}.jpg");

    private static ShaderMaterial Load(string name)
    {
        var material = new ShaderMaterial { Shader = GD.Load<Shader>($"res://world/{name}.gdshader") };
        material.SetShaderParameter("noise", Noise);
        return material;
    }

    private static ImageTexture CreateNoise()
    {
        var source = new FastNoiseLite
        {
            Seed = 11,
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            Frequency = 0.012f,
            FractalOctaves = 5,
        };
        var image = source.GetSeamlessImage(512, 512);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
