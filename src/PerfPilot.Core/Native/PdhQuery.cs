using System.Runtime.InteropServices;

namespace PerfPilot.Core.Native;

/// <summary>
/// Petite enveloppe autour de l'API PDH (compteurs de performances Windows).
/// Les chemins sont ajoutés en anglais (PdhAddEnglishCounter) pour fonctionner
/// quelle que soit la langue de Windows.
/// </summary>
public sealed class PdhQuery : IDisposable
{
    private const uint PDH_FMT_DOUBLE = 0x00000200;
    private const uint PDH_FMT_NOCAP100 = 0x00008000;
    private const uint PDH_MORE_DATA = 0x800007D2;
    private const uint ERROR_SUCCESS = 0;

    private IntPtr _query;
    private readonly Dictionary<string, IntPtr> _counters = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public PdhQuery()
    {
        if (PdhOpenQuery(null, IntPtr.Zero, out _query) != ERROR_SUCCESS)
        {
            _query = IntPtr.Zero;
        }
    }

    public bool IsValid => _query != IntPtr.Zero;

    /// <summary>Ajoute un compteur. Retourne false si le compteur n'existe pas sur ce PC.</summary>
    public bool TryAdd(string key, string englishPath)
    {
        if (!IsValid || _counters.ContainsKey(key))
        {
            return _counters.ContainsKey(key);
        }

        if (PdhAddEnglishCounter(_query, englishPath, IntPtr.Zero, out var counter) == ERROR_SUCCESS)
        {
            _counters[key] = counter;
            return true;
        }

        return false;
    }

    public bool Has(string key) => _counters.ContainsKey(key);

    public void Collect()
    {
        if (IsValid)
        {
            _ = PdhCollectQueryData(_query);
        }
    }

    /// <summary>Valeur d'un compteur simple (sans joker). Null si indisponible.</summary>
    public double? Get(string key)
    {
        if (!_counters.TryGetValue(key, out var counter))
        {
            return null;
        }

        if (PdhGetFormattedCounterValue(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, out _, out var value) != ERROR_SUCCESS)
        {
            return null;
        }

        return value.CStatus is 0 or 1 ? value.doubleValue : null;
    }

    /// <summary>Valeurs de toutes les instances d'un compteur avec joker (*).</summary>
    public IReadOnlyList<(string Instance, double Value)> GetArray(string key)
    {
        if (!_counters.TryGetValue(key, out var counter))
        {
            return [];
        }

        uint bufferSize = 0;
        uint itemCount = 0;
        var status = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref bufferSize, ref itemCount, IntPtr.Zero);
        if (status != PDH_MORE_DATA || bufferSize == 0)
        {
            return [];
        }

        var buffer = Marshal.AllocHGlobal((int)bufferSize);
        try
        {
            status = PdhGetFormattedCounterArray(counter, PDH_FMT_DOUBLE | PDH_FMT_NOCAP100, ref bufferSize, ref itemCount, buffer);
            if (status != ERROR_SUCCESS)
            {
                return [];
            }

            var result = new List<(string, double)>((int)itemCount);
            var itemSize = Marshal.SizeOf<PDH_FMT_COUNTERVALUE_ITEM>();
            for (int i = 0; i < itemCount; i++)
            {
                var item = Marshal.PtrToStructure<PDH_FMT_COUNTERVALUE_ITEM>(buffer + (i * itemSize));
                if (item.CStatus is 0 or 1)
                {
                    result.Add((Marshal.PtrToStringUni(item.szName) ?? string.Empty, item.doubleValue));
                }
            }

            return result;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_query != IntPtr.Zero)
        {
            _ = PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE
    {
        public uint CStatus;
        public double doubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PDH_FMT_COUNTERVALUE_ITEM
    {
        public IntPtr szName;
        public uint CStatus;
        public double doubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhOpenQuery(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhAddEnglishCounter(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PDH_FMT_COUNTERVALUE pValue);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    private static extern uint PdhGetFormattedCounterArray(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, ref uint lpdwItemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(IntPtr hQuery);
}
