using SnowboardAnywhere.Game.Ride;
using SnowboardAnywhere.Game.World;
using SnowboardAnywhere.Pack;
using SnowboardAnywhere.Sim;

namespace SnowboardAnywhere.ParkCheck
{
    /// <summary>
    /// A pack to lay one proposal after another on, each as the first after a boot: what a jump is laid on depends on which tiles
    /// are in. Only what was decoded from the pack's files is kept between them. One at a time: the rider's physics has static scratch.
    /// </summary>
    public sealed class LoadedPack
    {
        public PackReader Pack { get; }
        DemGround _first;

        public LoadedPack(PackReader pack) => Pack = pack;

        /// <summary>the ground and the tiles a boot has; ends the ride before it</summary>
        public RideSession Boot()
        {
            Pack.SetTilesAside();
            var ground = _first == null ? _first = new DemGround(Pack) : new DemGround(_first);
            // the check brings in its own tiles, on this thread, so the stream has none to report
            return new RideSession(new PackStream(Pack, _ => { }), ground, null);
        }
    }
}
