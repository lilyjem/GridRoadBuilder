using System;

namespace GridRoadBuilder.Core
{
    public enum RoadTier : byte { Local = 1, Collector = 2, Arterial = 3 }

    public sealed class ZoneMix
    {
        public static readonly ZoneMix Default = new ZoneMix(60, 20, 0, 10, 10);
        private readonly int[] _weights;
        public readonly bool Valid;

        public ZoneMix(int residential, int commercial, int industrial, int office, int vacant)
        {
            _weights = new[] { residential, commercial, industrial, office, vacant };
            int sum = 0;
            foreach (int value in _weights)
            {
                if (value < 0 || value > 100) return;
                sum += value;
            }
            Valid = sum == 100;
        }

        public int this[int index] => _weights[index];

        internal static GridZoneMode ByRoad(RoadTier tier)
        {
            return tier == RoadTier.Arterial ? GridZoneMode.CommercialLow :
                tier == RoadTier.Collector ? GridZoneMode.Office : GridZoneMode.ResidentialLow;
        }
    }

    internal sealed class ZoneAllocation
    {
        private static readonly GridZoneMode[] Modes = { GridZoneMode.ResidentialLow, GridZoneMode.CommercialLow,
            GridZoneMode.Industrial, GridZoneMode.Office, GridZoneMode.None };
        private readonly int[] _counts = new int[5];
        private int _total;

        // 以格数而非地块数计权，按缺额分配整个连续地块。同分按固定顺序选择。
        internal GridZoneMode Next(ZoneMix mix, int size)
        {
            long best = long.MinValue;
            int index = 0;
            for (int i = 0; i < 5; i++)
            {
                if (mix[i] == 0) continue;
                long deficit = (_total + size) * (long)mix[i] - 100L * _counts[i];
                if (deficit > best) { index = i; best = deficit; }
            }
            return Modes[index];
        }

        internal void Add(GridZoneMode mode, int size)
        {
            int index = Array.IndexOf(Modes,mode);
            if (index < 0) return;
            _counts[index] += size;
            _total += size;
        }

        private string Percent(int i) => Math.Round(100.0 * _counts[i] / _total, 1).ToString("0.#") + "%";
        internal string Summary => _total == 0 ? "无可用地块" :
            "住" + Percent(0) + " 商" + Percent(1) + " 工" + Percent(2) + " 办" + Percent(3) + " 空" + Percent(4);
    }
}
