using System;

namespace Hole_Table.Models
{
    /// <summary>Parçadan okunan veya tabloda gösterilen tek delik.</summary>
    public class HoleRecord
    {
        public string Id { get; set; }
        public int Number { get; set; }
        public string FeaturePath { get; set; }
        public string FeatureName { get; set; }

        /// <summary>Parça uzayında mm.</summary>
        public double PartX { get; set; }
        public double PartY { get; set; }
        public double PartZ { get; set; }

        /// <summary>Görünüm üzerinde kenar referansına göre mm.</summary>
        public double TableX { get; set; }
        public double TableZ { get; set; }

        /// <summary>Çizim görünümü 2D (mm).</summary>
        public double ViewX { get; set; }
        public double ViewY { get; set; }

        public double Diameter { get; set; }
        public double Depth { get; set; }
        public string Thread { get; set; }
        public string Type { get; set; }

        public string TypeKey => BuildTypeKey(Type, Diameter, Depth, Thread);

        public bool IsDeleted { get; set; }
        public string LabelDrawingTextName { get; set; }

        public static string BuildTypeKey(string type, double diameter, double depth, string thread)
        {
            return string.Format("{0}|{1:0.###}|{2:0.###}|{3}",
                (type ?? "").Trim().ToUpperInvariant(),
                diameter,
                depth,
                (thread ?? "").Trim().ToUpperInvariant());
        }

        public static string NewId() => Guid.NewGuid().ToString("N");
    }
}
