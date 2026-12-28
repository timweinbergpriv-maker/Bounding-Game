namespace Bounding.Sim;

/// <summary>Repeatable random numbers. Every soldier has a stream, so one more roll changes nobody else.</summary>
internal sealed class RandomStream
{
    private uint _state;

    public RandomStream(uint seed, int owner)
    {
        // Mix well, because neighbouring numbers would otherwise start with similar rolls.
        var mixed = seed + (uint)(owner + 1) * 0x9E3779B9u;
        mixed = (mixed ^ (mixed >> 16)) * 0x85EBCA6Bu;
        mixed = (mixed ^ (mixed >> 13)) * 0xC2B2AE35u;
        _state = Math.Max(1, mixed ^ (mixed >> 16));
    }

    /// <summary>A number from 0 up to but not including 1.</summary>
    public float Next()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return (_state >> 8) / (float)(1 << 24);
    }
}
