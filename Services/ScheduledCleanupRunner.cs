using System;
using System.IO;
using System.Linq;

namespace SwiftSweep.Services
{
    public static class ScheduledCleanupRunner
    {
        public static void Run()
        {
            new MaintenanceService().RunScheduled();
        }
    }
}
