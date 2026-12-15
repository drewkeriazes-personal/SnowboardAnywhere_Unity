using System;
using System.Threading;
using NUnit.Framework;
using SnowboardAnywhere.Game.World;

namespace SnowboardAnywhere.EngineFree.Tests
{
    public sealed class WorkersTests
    {
        const int Threads = 2;

        [Test]
        public void AThrowingItemIsReportedAndTheWorkersRunOn()
        {
            var boom = new InvalidOperationException("boom");
            Exception heard = null;
            using var pool = new WorkerPool(Threads, e => { if (e == boom) Volatile.Write(ref heard, e); });
            // as many throws as workers: a worker that died on one would leave the last item waiting
            for (int i = 0; i < Threads; i++) pool.Run(() => throw boom);
            using (var ran = new ManualResetEventSlim())
            {
                pool.Run(ran.Set);
                Assert.True(ran.Wait(TimeSpan.FromSeconds(30)), "an item after the throws still runs");
            }
            Repo.Until(() => Volatile.Read(ref heard) != null, () => { }, "the failure handler");
        }

        [Test]
        public void AThrowingHandlerDoesNotEndTheWorkers()
        {
            using var pool = new WorkerPool(Threads, e => throw new InvalidOperationException("handler"));
            for (int i = 0; i < Threads; i++) pool.Run(() => throw new InvalidOperationException("boom"));
            using var ran = new ManualResetEventSlim();
            pool.Run(ran.Set);
            Assert.True(ran.Wait(TimeSpan.FromSeconds(30)), "an item after the handler threw still runs");
        }

        [Test]
        public void RunAfterDisposeThrows()
        {
            var pool = new WorkerPool(Threads, e => { });
            pool.Dispose();
            Assert.Throws<InvalidOperationException>(() => pool.Run(() => { }));
        }
    }
}
