using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public sealed class GridDrawStateMachineTests
    {
        [Fact]
        public void StateMachine_ThreeClickWorkflow_TransitionsAndRejectsTooShortDrags()
        {
            GridDrawStateMachine sm = new GridDrawStateMachine();
            Assert.Equal(GridDrawStage.Idle, sm.Stage);

            // Click 1 locks Point A
            Assert.Equal(PrimaryClickOutcome.LockedA, sm.HandlePrimaryClick(new Vec2(0f, 0f), 0f));
            Assert.Equal(GridDrawStage.SelectingLength, sm.Stage);

            // Too-short Click 2 is ignored
            Assert.Equal(PrimaryClickOutcome.None, sm.HandlePrimaryClick(new Vec2(5f, 0f), 0f));
            Assert.Equal(GridDrawStage.SelectingLength, sm.Stage);

            // Valid Click 2 with 15-degree snap locks Point B
            Assert.Equal(PrimaryClickOutcome.LockedB, sm.HandlePrimaryClick(new Vec2(98f, 10f), 15f));
            Assert.Equal(GridDrawStage.SelectingWidth, sm.Stage);

            // Too-narrow Click 3 is ignored
            Assert.Equal(PrimaryClickOutcome.None, sm.HandlePrimaryClick(new Vec2(50f, 4f), 0f));
            Assert.Equal(GridDrawStage.SelectingWidth, sm.Stage);

            // Right-click steps back to SelectingLength
            Assert.True(sm.HandleSecondaryClick());
            Assert.Equal(GridDrawStage.SelectingLength, sm.Stage);

            // Lock B again, then valid C triggers CommitBuild
            Assert.Equal(PrimaryClickOutcome.LockedB, sm.HandlePrimaryClick(new Vec2(100f, 0f), 0f));
            Assert.Equal(PrimaryClickOutcome.CommitBuild, sm.HandlePrimaryClick(new Vec2(100f, 80f), 0f));

            sm.Reset();
            Assert.Equal(GridDrawStage.Idle, sm.Stage);
        }
    }
}
