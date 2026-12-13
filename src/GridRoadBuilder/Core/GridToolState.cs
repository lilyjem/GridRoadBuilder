using System;

namespace GridRoadBuilder.Core
{
    public enum GridDrawStage
    {
        Idle = 0,
        SelectingLength = 1,
        SelectingWidth = 2
    }

    public enum PrimaryClickOutcome
    {
        None = 0,
        LockedA = 1,
        LockedB = 2,
        CommitBuild = 3
    }

    /// <summary>
    /// Pure state machine for the 3-point grid drawing workflow:
    /// Click 1 (Origin A) -> Click 2 (Direction/Length B) -> Click 3 (Width C -> Build).
    /// </summary>
    public sealed class GridDrawStateMachine
    {
        public GridDrawStage Stage { get; private set; }
        public Vec2 PointA { get; private set; }
        public Vec2 PointB { get; private set; }
        public Vec2 HoverPoint { get; private set; }

        internal void BeginExtension(GridExtension edge)
        {
            PointA = edge.A;
            PointB = edge.B;
            HoverPoint = PointB;
            Stage = GridDrawStage.SelectingWidth;
        }

        public void UpdateHover(Vec2 worldXZ, float angleSnapDegrees)
        {
            if (Stage == GridDrawStage.SelectingLength)
            {
                HoverPoint = GridLayoutCalculator.SnapDirectionEndpoint(PointA, worldXZ, angleSnapDegrees);
            }
            else
            {
                HoverPoint = worldXZ;
            }
        }

        public PrimaryClickOutcome HandlePrimaryClick(Vec2 worldXZ, float angleSnapDegrees, int fixedWidth = 0)
        {
            switch (Stage)
            {
                case GridDrawStage.Idle:
                    PointA = worldXZ;
                    PointB = worldXZ;
                    HoverPoint = worldXZ;
                    Stage = GridDrawStage.SelectingLength;
                    return PrimaryClickOutcome.LockedA;

                case GridDrawStage.SelectingLength:
                {
                    Vec2 snappedB = GridLayoutCalculator.SnapDirectionEndpoint(PointA, worldXZ, angleSnapDegrees);
                    if (Vec2.Distance(PointA, snappedB) < GridSpec.MinDragLengthMeters)
                    {
                        return PrimaryClickOutcome.None;
                    }

                    PointB = snappedB;
                    HoverPoint = snappedB;
                    Stage = GridDrawStage.SelectingWidth;
                    return PrimaryClickOutcome.LockedB;
                }

                case GridDrawStage.SelectingWidth:
                {
                    Vec2 axisU = (PointB - PointA).Normalized;
                    Vec2 axisV = axisU.PerpendicularLeft;
                    float width = Math.Abs(Vec2.Dot(worldXZ - PointA, axisV));
                    if (fixedWidth == 0 && width < GridSpec.MinDragLengthMeters)
                    {
                        return PrimaryClickOutcome.None;
                    }

                    HoverPoint = worldXZ;
                    return PrimaryClickOutcome.CommitBuild;
                }

                default:
                    return PrimaryClickOutcome.None;
            }
        }

        public bool HandleSecondaryClick()
        {
            if (Stage == GridDrawStage.SelectingWidth)
            {
                Stage = GridDrawStage.SelectingLength;
                HoverPoint = PointB;
                return true;
            }

            if (Stage == GridDrawStage.SelectingLength)
            {
                Reset();
                return true;
            }

            return false;
        }

        public void Reset()
        {
            Stage = GridDrawStage.Idle;
            PointA = Vec2.Zero;
            PointB = Vec2.Zero;
            HoverPoint = Vec2.Zero;
        }
    }
}
