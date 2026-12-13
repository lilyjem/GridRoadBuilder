using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public sealed class UndoHistoryTests
    {
        [Fact]
        public void UndoHistory_MaintainsLifoAndEvictsOldestAtCapacity()
        {
            UndoHistory history = new UndoHistory(2);

            GridBuildRecord r1 = new GridBuildRecord { Summary = "first" };
            r1.SegmentIds.Add(1);

            GridBuildRecord r2 = new GridBuildRecord { Summary = "second" };
            r2.SegmentIds.Add(2);

            GridBuildRecord r3 = new GridBuildRecord { Summary = "third" };
            r3.SegmentIds.Add(3);

            history.Push(r1);
            history.Push(r2);
            history.Push(r3);

            Assert.Equal(2, history.Count);
            Assert.Equal("third", history.Peek().Summary);

            GridBuildRecord popped;
            Assert.True(history.TryPop(out popped));
            Assert.Equal("third", popped.Summary);

            Assert.True(history.TryPop(out popped));
            Assert.Equal("second", popped.Summary);

            Assert.False(history.TryPop(out popped));
            Assert.Null(popped);
        }
    }
}
