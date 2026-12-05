public static class World
{
    public const float WaterLevel = 3.0f;
    public const int CharacterLayer = 8;
    public const int GroundLayers = ~(1 << CharacterLayer | 1 << 2);
}
