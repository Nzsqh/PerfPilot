using System.Runtime.InteropServices;
using PerfPilot.Core.Native;

namespace PerfPilot.Core.Cleaning;

/// <summary>Taille et vidage de la corbeille (tous les lecteurs) via l'API Shell.</summary>
public class RecycleBinService
{
    public virtual (long Size, long Count) Query()
    {
        var info = new NativeMethods.SHQUERYRBINFO { cbSize = Marshal.SizeOf<NativeMethods.SHQUERYRBINFO>() };
        var hr = NativeMethods.SHQueryRecycleBin(null, ref info);
        return hr == 0 ? (info.i64Size, info.i64NumItems) : (0, 0);
    }

    public virtual bool Empty()
    {
        var hr = NativeMethods.SHEmptyRecycleBin(
            IntPtr.Zero,
            null,
            NativeMethods.SHERB_NOCONFIRMATION | NativeMethods.SHERB_NOPROGRESSUI | NativeMethods.SHERB_NOSOUND);

        // S_OK, ou E_UNEXPECTED quand la corbeille est déjà vide.
        return hr == 0 || hr == unchecked((int)0x8000FFFF);
    }
}
