namespace SnowboardAnywhere.Game.Trees
{
    /// <summary>
    /// The forest's before / after switches from the command line (TS World.ts, Game.ts), each at TS's default.
    /// <see cref="TreeRenderer"/> takes them at Init (the tree lines and stem clumps build into the generator) and reads
    /// the rest each tick.
    /// </summary>
    public sealed class ForestKnobs
    {
        /// <summary>the pack's baked tree lines (off: -notreelines, FEAT-333)</summary>
        public bool TreeLines = true;
        /// <summary>the generated stems in clumps (off: -evenstems, FEAT-337)</summary>
        public bool StemClumps = true;
        /// <summary>every tree sunk by the settled snowpack at its base (off: -noburial, on the bare ground as TS)</summary>
        public bool SnowBurial = true;
        /// <summary>the glade trees' low branches trimmed (off: -notrim, FEAT-303)</summary>
        public bool Trim = true;
        /// <summary>
        /// snow in pads along the near branches and down one side of the near trunks (off: -nosnowpads, round patches as TS)
        /// </summary>
        public bool SnowPads = true;
        /// <summary>the impostors past LOD2 (off: -noimpostors, LOD2's crossed quads to the far edge)</summary>
        public bool Impostors = true;
        /// <summary>the far forest's clump impostors (off: -noclumps, FEAT-292)</summary>
        public bool Clumps = true;
        /// <summary>m the clumps reach at least (-clumpfar)</summary>
        public double ClumpFar = Trees.Clumps.FarMin;
        /// <summary>m the LOD0 cards reach, over the Trees setting's, at least 10 (-lod0, BUG-107); null: the setting's</summary>
        public double? Lod0Reach;
    }
}
