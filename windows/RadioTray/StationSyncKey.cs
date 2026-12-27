using System;
using System.Security.Cryptography;
using System.Text;

namespace RadioTray
{
    /// <summary>La chiave di GitHub, cifrata con l'utente di Windows (DPAPI): copiata su un altro PC non serve.</summary>
    internal static partial class StationSync
    {
        public static string Protect(string token) =>
            Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(token), null, DataProtectionScope.CurrentUser));

        public static string Unprotect(string stored)
        {
            if (string.IsNullOrEmpty(stored)) return null;
            try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) { Log.Write("Chiave di GitHub non leggibile: " + e.Message); return null; }
        }
    }
}
