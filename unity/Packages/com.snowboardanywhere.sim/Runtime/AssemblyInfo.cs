using System.Runtime.CompilerServices;

// The TS parity tests feed Replay and Outrun on TS's frame timers through internals, so the rest still checks against TS.
[assembly: InternalsVisibleTo("SnowboardAnywhere.Sim.Tests")]
