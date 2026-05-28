using System;
using System.Collections.Generic;

namespace Hole_Table.Models
{
    /// <summary>Çizimde saklanan delik tablosu oturumu (güncelleme / eşleme için).</summary>
    [Serializable]
    public class HoleTableSession
    {
        public const int SchemaVersion = 1;
        public const string StateMarkerPrefix = "HOLE_TABLE_STATE::";

        public int Version { get; set; } = SchemaVersion;
        public string ViewName { get; set; }
        public string SheetName { get; set; }
        public string PartDocumentPath { get; set; }
        public bool UsePartXAxis { get; set; }
        public string DatumEdge1Name { get; set; }
        public string DatumEdge2Name { get; set; }
        public string TableDrawingName { get; set; }
        public string StateTextName { get; set; }
        public List<PersistedHole> Holes { get; set; } = new List<PersistedHole>();

        [Serializable]
        public class PersistedHole
        {
            public string Id { get; set; }
            public int Number { get; set; }
            public string FeaturePath { get; set; }
            public double PartX { get; set; }
            public double PartY { get; set; }
            public double PartZ { get; set; }
            public double Diameter { get; set; }
            public double Depth { get; set; }
            public string Thread { get; set; }
            public string Type { get; set; }
            public string LabelDrawingTextName { get; set; }
            public bool Deleted { get; set; }
        }
    }
}
