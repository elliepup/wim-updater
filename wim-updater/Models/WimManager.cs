using System.IO;
using Microsoft.Dism;

namespace wim_updater.Models;

public static class WimManager
{
    public static bool UpdateWim(string wimPath, IEnumerable<string> msuPaths)
    {
        if (!File.Exists(wimPath))
        {
            return false;
        }
        
        DismApi.Initialize(DismLogLevel.LogErrors);
        try
        {
            using var session = DismApi.OpenOfflineSession(wimPath);
            msuPaths.ToList()
                .ForEach(msuPath 
                    => DismApi.AddPackage(session, msuPath, true, true));
            
            // TODO: not sure what else we need to do here, also not sure if this works since I have no WIM files
            // but I'm assuming this is the correct way to do it based off the documentation
            return true;
        }
        catch (Exception)
        {
            return false;
        }
        finally
        {
            DismApi.Shutdown();
        }
    }
}