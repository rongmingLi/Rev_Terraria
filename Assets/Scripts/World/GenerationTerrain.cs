namespace TerrariaMod.World
{
    /// <summary>
    /// Planned ground and rock boundaries per column during world creation.
    /// Local holes, structures and material changes do not redefine these boundaries.
    /// </summary>
    public sealed class GenerationTerrain
    {
        private readonly int[] _ground;
        private readonly int[] _rock;

        internal GenerationTerrain(int width)
        {
            _ground = new int[width];
            _rock = new int[width];
        }

        public int GroundAt(int x) => _ground[x];
        public int RockAt(int x) => _rock[x];

        internal void SetBaseColumn(int x, int groundY, int rockY)
        {
            _ground[x] = groundY;
            _rock[x] = rockY;
        }

        // Replacing the surface with soil or sand can cover the original top of the rock layer.
        internal void ReplaceGround(int x, int groundY, int rockCoverEndY)
        {
            _ground[x] = groundY;
            if (_rock[x] < rockCoverEndY) _rock[x] = rockCoverEndY;
        }
    }
}
