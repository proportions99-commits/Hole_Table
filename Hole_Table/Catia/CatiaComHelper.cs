using System;
using System.Globalization;

namespace Hole_Table.Catia
{
    internal static class CatiaComHelper
    {
        public static string SafeString(dynamic obj, string defaultValue = "")
        {
            try
            {
                if (obj == null) return defaultValue;
                return Convert.ToString(obj, CultureInfo.InvariantCulture) ?? defaultValue;
            }
            catch
            {
                return defaultValue;
            }
        }

        public static double SafeDouble(dynamic obj, double defaultValue = 0)
        {
            try
            {
                if (obj == null) return defaultValue;
                return Convert.ToDouble(obj, CultureInfo.InvariantCulture);
            }
            catch
            {
                return defaultValue;
            }
        }

        public static int SafeInt(dynamic obj, int defaultValue = 0)
        {
            try
            {
                if (obj == null) return defaultValue;
                return Convert.ToInt32(obj, CultureInfo.InvariantCulture);
            }
            catch
            {
                return defaultValue;
            }
        }

        public static object GetMember(dynamic obj, string name)
        {
            if (obj == null) return null;
            try { return obj.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, obj, null); } catch { }
            try { return obj.GetType().InvokeMember(name, System.Reflection.BindingFlags.InvokeMethod, null, obj, null); } catch { }
            return null;
        }

        public static string GetDocumentPath(dynamic document)
        {
            try
            {
                object path = document.FullName;
                if (path != null) return path.ToString();
            }
            catch { }
            try
            {
                object path = document.Path;
                object name = document.Name;
                if (path != null && name != null)
                    return System.IO.Path.Combine(path.ToString(), name.ToString());
            }
            catch { }
            try { return document.Name?.ToString(); } catch { }
            return string.Empty;
        }

        public static bool IsDrawingDocument(dynamic doc)
        {
            try
            {
                string t = doc.Type?.ToString() ?? "";
                if (t.IndexOf("Drawing", StringComparison.OrdinalIgnoreCase) >= 0)
                    return true;
            }
            catch { }
            try
            {
                dynamic sheets = doc.Sheets;
                return sheets != null;
            }
            catch { }
            return false;
        }
    }
}
