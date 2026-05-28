using System;
using System.Runtime.InteropServices;

namespace Hole_Table.Catia
{
    /// <summary>Çalışan CATIA oturumuna bağlanır (CATIA V5 2020+).</summary>
    public static class CatiaConnector
    {
        [DllImport("oleaut32.dll", PreserveSig = true)]
        private static extern int GetActiveObject(ref Guid rclsid, IntPtr reserved, out IntPtr ppunk);

        public static bool TryConnect(out dynamic catia, out string error)
        {
            catia = null;
            error = string.Empty;
            try
            {
                Type prog = Type.GetTypeFromProgID("CATIA.Application");
                if (prog == null)
                {
                    error = "CATIA yüklü değil veya ProgID bulunamadı.";
                    return false;
                }

                Guid clsid = prog.GUID;
                IntPtr pUnk = IntPtr.Zero;
                int hr = 1;
                try
                {
                    hr = GetActiveObject(ref clsid, IntPtr.Zero, out pUnk);
                }
                catch
                {
                    hr = 1;
                    pUnk = IntPtr.Zero;
                }

                if (hr == 0 && pUnk != IntPtr.Zero)
                {
                    try
                    {
                        catia = Marshal.GetObjectForIUnknown(pUnk);
                        return catia != null;
                    }
                    finally
                    {
                        try { Marshal.Release(pUnk); } catch { }
                    }
                }

                catia = Activator.CreateInstance(prog);
                if (catia == null)
                {
                    error = "CATIA başlatılamadı.";
                    return false;
                }

                try { catia.Visible = 1; } catch { }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
