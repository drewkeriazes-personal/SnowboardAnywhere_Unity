using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace SnowboardAnywhere.Game.Trees.Tests
{
    /// <summary>
    /// TreeRenderer's instance pages: allocation and freeing, the upload budget, a slot replaced under its key, and the
    /// wait for the ground under a tree or rock cell (TS cell.grounded), against a fake GPU buffer.
    /// </summary>
    public sealed class TreePagesTests
    {
        const int Page = TreePages<int, string>.Page;
        static readonly (int, int, int) Key = (1, 9999, 9999), Other = (0, 1, 2);
        static readonly double[] Rect = { 1e7, 1e7, 1e7 + 100, 1e7 + 100 };

        sealed class FakeBuffer : ITreeInstanceBuffer<int>
        {
            public readonly List<(int oldPages, int newPages)> Grows = new List<(int, int)>();
            public readonly List<(int from, int to, int count)> Writes = new List<(int, int, int)>();
            public int[] Data = new int[0];

            public void Grow(int oldPages, int newPages)
            {
                Grows.Add((oldPages, newPages));
                var nb = new int[newPages * Page];
                Array.Copy(Data, nb, oldPages * Page);
                Data = nb;
            }

            public void Write(int[] data, int from, int to, int count)
            {
                Writes.Add((from, to, count));
                Array.Copy(data, from, Data, to, count);
            }
        }

        FakeBuffer gpu;
        TreePages<int, string> pages;
        bool ready;

        [SetUp]
        public void Make()
        {
            gpu = new FakeBuffer();
            pages = new TreePages<int, string>(gpu);
            ready = false;
        }

        /// <summary>n instances numbered from first, so the buffer shows whose they are</summary>
        static int[] Instances(int n, int first = 1) => Enumerable.Range(first, n).ToArray();

        void Put((int, int, int) key, int n, double[] ground = null, int first = 1) =>
            pages.Put(key, Instances(n, first), key.ToString(), ground);

        void WaitForTheRect() => pages.GroundReady = (x0, y0, x1, y1) => x0 != Rect[0] || ready;

        TreePages<int, string>.Slot Live((int, int, int) key) => pages.Live.Single(s => s.Key.Equals(key));

        [Test]
        public void GrowsByHalfWhenFullAndHandsOutTheLowestPageFirst()
        {
            Put(Key, 1);
            Assert.AreEqual(new[] { (0, 1024) }, gpu.Grows, "the first page grows the buffer to 1024 pages");
            pages.Upload(0);
            Assert.AreEqual(new[] { 0 }, Live(Key).Pages, "page 0 first");
            Put(Other, 1023 * Page);
            pages.Upload(0);
            Assert.AreEqual(Enumerable.Range(1, 1023), Live(Other).Pages, "then 1 up, in order");
            Put((2, 0, 0), 1);
            Assert.AreEqual(new[] { (0, 1024), (1024, 1536) }, gpu.Grows, "full: half as many again, the 1024 up copied");
            Put((2, 0, 1), 512 * Page + 1);
            Assert.AreEqual((1536, 2304), gpu.Grows.Last());
            Assert.AreEqual(2304, pages.Capacity);
        }

        [Test]
        public void FreedPagesAreReusedFirst()
        {
            Put(Key, 3 * Page);
            pages.Upload(0);
            pages.Remove(Key);
            Put(Other, Page);
            pages.Upload(0);
            Assert.AreEqual(new[] { 2 }, Live(Other).Pages, "the last page freed is the first given");
            Assert.AreEqual(1, gpu.Grows.Count);
        }

        [Test]
        public void PageSpansCoverTheCount()
        {
            Put(Key, 2 * Page + 5);
            pages.Upload(0);
            var s = Live(Key);
            Assert.AreEqual(new[] { (0, Page), (Page, Page), (2 * Page, 5) }, Enumerable.Range(0, 3).Select(s.Span));
            Assert.AreEqual(Instances(2 * Page + 5), gpu.Data.Take(2 * Page + 5), "every instance where its page says");
        }

        [Test]
        public void TheBudgetGoesInWholePagesAndZeroOrLessIsEverything()
        {
            Put(Key, 3 * Page);
            pages.Upload(1);
            Assert.AreEqual(1, gpu.Writes.Count, "a budget of 1 still sends a whole page");
            Assert.AreEqual(0, pages.Live.Count, "not drawn until every page is up");
            pages.Upload(Page + 1);
            Assert.AreEqual(3, gpu.Writes.Count, "1025: two pages");
            Assert.AreEqual(1, pages.Live.Count);
            Assert.AreEqual(0, pages.Queued);
            Put(Other, 5 * Page);
            pages.Upload(0);
            Assert.AreEqual(8, gpu.Writes.Count, "0: everything");
            Put((2, 0, 0), 5 * Page);
            pages.Upload(-1);
            Assert.AreEqual(13, gpu.Writes.Count, "less than 0: everything");
        }

        [Test]
        public void TheBudgetCarriesOnIntoTheNextSlotInOrder()
        {
            Put(Key, Page);
            Put(Other, Page);
            pages.Upload(Page + 1);
            Assert.AreEqual(2, pages.Live.Count, "both, first queued first");
            Assert.AreEqual(new[] { 0, Page }, gpu.Writes.Select(w => w.to));
        }

        [Test]
        public void AReplacedSlotKeepsDrawingUntilItsSuccessorIsUp()
        {
            Put(Key, 2 * Page);
            pages.Upload(0);
            Put(Key, 2 * Page, first: 100000);
            Assert.AreEqual(new[] { 0, 1 }, Live(Key).Pages, "the old slot draws while the new one waits");
            pages.Upload(1);
            Assert.AreEqual(new[] { 0, 1 }, Live(Key).Pages, "and while it is half up");
            pages.Upload(1);
            Assert.AreEqual(new[] { 2, 3 }, Live(Key).Pages, "then the new one");
            Put(Other, 2 * Page);
            pages.Upload(0);
            Assert.AreEqual(new[] { 1, 0 }, Live(Other).Pages, "the old pages came back");
        }

        [Test]
        public void UnqueueMidUploadFreesThePages()
        {
            Put(Key, 3 * Page);
            pages.Upload(1);
            pages.Unqueue(Key);
            Assert.AreEqual(0, pages.Queued);
            Assert.AreEqual(0, pages.Live.Count);
            Put(Other, 3 * Page);
            pages.Upload(0);
            Assert.AreEqual(new[] { 0, 1, 2 }, Live(Other).Pages.OrderBy(p => p), "all three back, none lost");
            Assert.AreEqual(1, gpu.Grows.Count);
        }

        [Test]
        public void AnEmptyPutTakesTheKeyOutAndAnEmptyStagedCellGoesLive()
        {
            Put(Key, 10);
            pages.Upload(0);
            Put(Key, 0);
            Assert.AreEqual(0, pages.Live.Count, "an empty Put takes out what was drawn");
            pages.Enqueue(Other, new int[0], "empty cell", null);
            pages.Upload(0);
            Assert.AreEqual(0, Live(Other).Pages.Length, "a staged cell with no trees is live with no pages");
            Assert.AreEqual((0L, 1), pages.LiveIn(Other.Item1));
        }

        [Test]
        public void QueuedAndHeldCountUntilUploadedOrGrounded()
        {
            WaitForTheRect();
            Put(Key, 1, Rect);
            Put(Other, 1);
            Assert.AreEqual((1, 1), (pages.Held, pages.Queued), "what TreeRenderer.Settled waits on");
            ready = true;
            pages.RetryHeld();
            Assert.AreEqual((0, 2), (pages.Held, pages.Queued));
            pages.Upload(0);
            Assert.AreEqual((0, 0), (pages.Held, pages.Queued));
        }

        [Test]
        public void ACellWaitsForItsGroundAndStaysGroundedUntilRemoved()
        {
            WaitForTheRect();
            Put(Key, 1, Rect);
            Assert.AreEqual(1, pages.Held, "held while the ground under it is coming");
            Assert.AreEqual(0, gpu.Grows.Count, "a held slot takes no pages");
            pages.RetryHeld();
            Assert.AreEqual(1, pages.Held, "still held");
            ready = true;
            pages.RetryHeld();
            Assert.AreEqual(0, pages.Held, "up once it is real");
            ready = false;
            Put(Key, 1, Rect);
            Assert.AreEqual(0, pages.Held, "a regenerated cell under a grounded key goes straight up");
            Put(Key, 0, Rect);
            Put(Key, 1, Rect);
            Assert.AreEqual(0, pages.Held, "an empty Put keeps the key grounded");
            pages.Remove(Key);
            Put(Key, 1, Rect);
            Assert.AreEqual(1, pages.Held, "removed (the cell dropped): it waits again");
            pages.Remove(Key);
            Assert.AreEqual(0, pages.Held, "a held cell removed leaves nothing behind");
        }

        [Test]
        public void WithNoRectOrNoGroundCheckNothingWaits()
        {
            WaitForTheRect();
            Put(Key, 1);
            Assert.AreEqual(0, pages.Held, "no rect");
            pages.GroundReady = null;
            Put(Other, 1, Rect);
            Assert.AreEqual(0, pages.Held, "no ground check");
        }

        [Test]
        public void HeldSlotsAreAskedLastHeldFirst()
        {
            var asked = new List<double>();
            pages.GroundReady = (x0, y0, x1, y1) => { asked.Add(x0); return ready; };
            pages.Put(Key, Instances(1), "a", new[] { 1.0, 0, 2, 1 });
            pages.Put(Other, Instances(1), "b", new[] { 2.0, 0, 3, 1 });
            asked.Clear();
            ready = true;
            pages.RetryHeld();
            Assert.AreEqual(new[] { 2.0, 1.0 }, asked, "from the end of the held list, as TreeRenderer.Tick did");
            pages.Upload(0);
            Assert.AreEqual(new[] { Other, Key }, pages.Live.Select(s => s.Key), "and queued in that order");
        }

        [Test]
        public void AThrowingGroundCheckAddsNothing()
        {
            pages.GroundReady = (x0, y0, x1, y1) => throw new InvalidOperationException("ground");
            Assert.Throws<InvalidOperationException>(() => Put(Key, 1, Rect));
            Assert.AreEqual((0, 0, 0), (pages.Held, pages.Queued, pages.Capacity), "no slot and no pages left behind");
        }

        [Test]
        public void ClearForgetsEverything()
        {
            WaitForTheRect();
            ready = true;
            Put(Key, 1, Rect);
            Put(Other, 1);
            pages.Upload(0);
            pages.Clear();
            Assert.AreEqual((0, 0, 0, 0), (pages.Held, pages.Queued, pages.Live.Count, pages.Capacity));
            ready = false;
            Put(Key, 1, Rect);
            Assert.AreEqual(1, pages.Held, "no key stays grounded");
            Put(Other, 1);
            Assert.AreEqual((0, 1024), gpu.Grows.Last(), "the next slot grows a new buffer from nothing");
        }
    }
}
