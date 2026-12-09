using System.ComponentModel;
using System.Diagnostics;

namespace BB711SimConnectBridge.Services;

internal static class MsfsProcessMonitor
{
    private static readonly string[] MsfsProcessNames =
    {
        "FlightSimulator2024",
        "FlightSimulator"
    };

    public static bool IsMsfsProcessRunning()
    {
        foreach (var name in MsfsProcessNames)
        {
            Process[]? processes = null;
            try
            {
                processes = Process.GetProcessesByName(name);
                foreach (var proc in processes)
                {
                    try
                    {
                        if (!proc.HasExited)
                            return true;
                    }
                    catch (Win32Exception)
                    {
                        // Elevated MSFS process still exists even if HasExited is access-denied
                        return true;
                    }
                    catch
                    {
                        // Process exited between enumeration and HasExited check
                    }
                }
            }
            catch
            {
                // Ignore enumeration errors
            }
            finally
            {
                if (processes != null)
                {
                    foreach (var proc in processes)
                    {
                        try { proc.Dispose(); } catch { }
                    }
                }
            }
        }

        return false;
    }
}
