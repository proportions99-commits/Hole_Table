using System;
using System.Web.Script.Serialization;
using Hole_Table.Models;

namespace Hole_Table.Services
{
    public static class StatePersistence
    {
        private static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer
        {
            MaxJsonLength = int.MaxValue
        };

        public static string Serialize(HoleTableSession session)
        {
            string json = Serializer.Serialize(session);
            return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));
        }

        public static HoleTableSession Deserialize(string payload)
        {
            if (string.IsNullOrWhiteSpace(payload))
                return null;
            byte[] data = Convert.FromBase64String(payload.Trim());
            string json = System.Text.Encoding.UTF8.GetString(data);
            return Serializer.Deserialize<HoleTableSession>(json);
        }

        public static string ExtractPayload(string fullText)
        {
            if (string.IsNullOrEmpty(fullText))
                return null;
            int idx = fullText.IndexOf(HoleTableSession.StateMarkerPrefix, StringComparison.Ordinal);
            if (idx < 0)
                return null;
            return fullText.Substring(idx + HoleTableSession.StateMarkerPrefix.Length);
        }

        public static string BuildStateText(HoleTableSession session)
        {
            return HoleTableSession.StateMarkerPrefix + Serialize(session);
        }
    }
}
