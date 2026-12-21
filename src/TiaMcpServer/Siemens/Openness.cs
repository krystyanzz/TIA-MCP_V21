using System;
using System.Security.Principal;
using System.Threading.Tasks;

namespace TiaMcpServer.Siemens
{
    public static class Openness
    {
        private const string OpennessGroupName = "Siemens TIA Openness";

        public static int TiaMajorVersion { get; private set; }

        public static void Initialize(int? tiaMajorVersion = null)
        {
            TiaMajorVersion = tiaMajorVersion ?? TiaPortalVersion.Major;
            Engineering.TiaMajorVersion = TiaMajorVersion;

            // Library consumers (including the test host) do not execute Program.Main,
            // so register the Siemens.Engineering resolver here as part of initialization.
            // Remove first to keep repeated Initialize calls idempotent.
            System.AppDomain.CurrentDomain.AssemblyResolve -= Engineering.Resolver;
            System.AppDomain.CurrentDomain.AssemblyResolve += Engineering.Resolver;

        }

        public static Task<bool> IsUserInGroup()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var groupAccount = new NTAccount(Environment.MachineName, OpennessGroupName);
                    var groupSid = (SecurityIdentifier)groupAccount.Translate(typeof(SecurityIdentifier));
                    var principal = new WindowsPrincipal(identity);
                    return Task.FromResult(principal.IsInRole(groupSid));
                }
            }
            catch (IdentityNotMappedException)
            {
                return Task.FromResult(false);
            }
        }
    }
}
