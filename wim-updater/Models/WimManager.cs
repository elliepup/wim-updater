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
            
            // TODO: not sure what else we need to do here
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