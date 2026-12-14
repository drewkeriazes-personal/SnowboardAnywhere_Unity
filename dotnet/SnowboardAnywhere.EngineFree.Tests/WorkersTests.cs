using System;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    public sealed class WorkersTests
    {
        [Test]
        public void AThrowingItemIsReportedAndTheWorkersRunOn()
        {
            var boom = new InvalidOperationException("boom");
            Exception heard = null;
            void Hear(Exception e) { if (e == boom) heard = e; }
            Workers.Failed += Hear;
            try
            {
                // as many throws as workers: a worker that died on one would leave the last item waiting
                for (int i = 0; i < Workers.Count; i++) Workers.Run(() => throw boom);
                using (var ran = new ManualResetEventSlim())
                {
                    Workers.Run(ran.Set);
                    Assert.True(ran.Wait(TimeSpan.FromSeconds(30)), "an item after the throws still runs");
                }
                Repo.Until(() => Volatile.Read(ref heard) != null, () => { }, "Workers.Failed");
            }
            finally { Workers.Failed -= Hear; }
        }
    }
}
