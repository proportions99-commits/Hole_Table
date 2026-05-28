using System;
using System.Collections.Generic;
using System.Linq;
using Hole_Table.Models;

namespace Hole_Table.Services
{
    /// <summary>Revizyon güncellemelerinde delikleri kimlik ile eşler (link kopmadan).</summary>
    public static class HoleMatcher
    {
        private const double PositionToleranceMm = 2.0;
        private const double DiameterToleranceMm = 0.05;

        public static List<HoleRecord> MergeForUpdate(
            HoleTableSession session,
            List<HoleRecord> currentHoles,
            out List<HoleRecord> matchedCurrent)
        {
            matchedCurrent = new List<HoleRecord>();
            var result = new List<HoleRecord>();
            var usedCurrent = new HashSet<HoleRecord>();

            var persisted = session?.Holes ?? new List<HoleTableSession.PersistedHole>();
            int maxNumber = persisted.Count > 0 ? persisted.Max(h => h.Number) : 0;

            foreach (var old in persisted.OrderBy(h => h.Number))
            {
                HoleRecord match = FindBestMatch(old, currentHoles, usedCurrent);
                if (match != null)
                {
                    usedCurrent.Add(match);
                    matchedCurrent.Add(match);
                    match.Id = old.Id;
                    match.Number = old.Number;
                    match.LabelDrawingTextName = old.LabelDrawingTextName;
                    match.IsDeleted = false;
                    result.Add(match);
                }
                else
                {
                    result.Add(new HoleRecord
                    {
                        Id = old.Id,
                        Number = old.Number,
                        FeaturePath = old.FeaturePath,
                        PartX = old.PartX,
                        PartY = old.PartY,
                        PartZ = old.PartZ,
                        Diameter = old.Diameter,
                        Depth = old.Depth,
                        Thread = old.Thread,
                        Type = old.Type,
                        LabelDrawingTextName = old.LabelDrawingTextName,
                        IsDeleted = true
                    });
                }
            }

            foreach (var cur in currentHoles.Where(h => !usedCurrent.Contains(h)))
            {
                maxNumber++;
                cur.Id = HoleRecord.NewId();
                cur.Number = maxNumber;
                cur.IsDeleted = false;
                result.Add(cur);
                matchedCurrent.Add(cur);
            }

            return result;
        }

        public static List<HoleRecord> AssignNewNumbers(List<HoleRecord> holes)
        {
            var sorted = SortForTable(holes);
            int n = 1;
            foreach (var h in sorted)
            {
                if (string.IsNullOrEmpty(h.Id))
                    h.Id = HoleRecord.NewId();
                h.Number = n++;
                h.IsDeleted = false;
            }
            return sorted;
        }

        public static List<HoleRecord> SortForTable(List<HoleRecord> holes)
        {
            return holes
                .OrderBy(h => h.TypeKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(h => h.TableZ)
                .ThenBy(h => h.TableX)
                .ThenBy(h => h.PartX)
                .ThenBy(h => h.PartY)
                .ToList();
        }

        private static HoleRecord FindBestMatch(
            HoleTableSession.PersistedHole old,
            List<HoleRecord> current,
            HashSet<HoleRecord> used)
        {
            HoleRecord byPath = null;
            if (!string.IsNullOrEmpty(old.FeaturePath))
            {
                byPath = current.FirstOrDefault(c =>
                    !used.Contains(c) &&
                    string.Equals(c.FeaturePath, old.FeaturePath, StringComparison.OrdinalIgnoreCase));
                if (byPath != null)
                    return byPath;
            }

            HoleRecord best = null;
            double bestScore = double.MaxValue;

            foreach (var c in current)
            {
                if (used.Contains(c))
                    continue;

                if (!SameType(old.Type, old.Diameter, old.Depth, old.Thread, c))
                    continue;

                double dist = Distance(old.PartX, old.PartY, old.PartZ, c.PartX, c.PartY, c.PartZ);
                if (dist > PositionToleranceMm * 3)
                    continue;

                double score = dist;
                if (!string.IsNullOrEmpty(old.FeaturePath) &&
                    string.Equals(old.FeaturePath, c.FeatureName, StringComparison.OrdinalIgnoreCase))
                    score -= 5;

                if (score < bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }

            return best;
        }

        private static bool SameType(string type, double dia, double depth, string thread, HoleRecord c)
        {
            if (Math.Abs(dia - c.Diameter) > DiameterToleranceMm)
                return false;
            if (Math.Abs(depth - c.Depth) > DiameterToleranceMm)
                return false;
            if (!string.Equals((thread ?? "").Trim(), (c.Thread ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.Equals((type ?? "").Trim(), (c.Type ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                return false;
            return true;
        }

        private static double Distance(double x1, double y1, double z1, double x2, double y2, double z2)
        {
            double dx = x1 - x2, dy = y1 - y2, dz = z1 - z2;
            return Math.Sqrt(dx * dx + dy * dy + dz * dz);
        }
    }
}
