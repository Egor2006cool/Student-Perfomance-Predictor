using System;
using System.Security.Cryptography;
using System.Text;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Защищает только идентифицирующее имя средствами DPAPI текущего пользователя Windows.
    /// Числовые поля SQLite этой реализацией не шифруются.
    /// </summary>
    internal static class StudentNameProtector
    {
        private const string Prefix = "spp-dpapi-v1:";
        private static readonly byte[] Entropy =
            Encoding.UTF8.GetBytes("StudentPerformancePredictor|StudentName|v1");

        public static bool IsProtected(string value)
        {
            return !string.IsNullOrEmpty(value) &&
                value.StartsWith(Prefix, StringComparison.Ordinal);
        }

        public static string Protect(string value)
        {
#if NET6_0_OR_GREATER
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("DPAPI-защита имён доступна только в Windows.");
#endif
            if (value == null)
                value = string.Empty;

            byte[] plainBytes = Encoding.UTF8.GetBytes(value);
            byte[] protectedBytes = ProtectedData.Protect(
                plainBytes, Entropy, DataProtectionScope.CurrentUser);

            return Prefix + Convert.ToBase64String(protectedBytes);
        }

        public static string Unprotect(string value)
        {
            if (string.IsNullOrEmpty(value) || !IsProtected(value))
                return value ?? string.Empty;

#if NET6_0_OR_GREATER
            if (!OperatingSystem.IsWindows())
                throw new PlatformNotSupportedException("DPAPI-защищённые имена можно расшифровать только в Windows под исходной учётной записью пользователя.");
#endif

            try
            {
                string payload = value.Substring(Prefix.Length);
                byte[] protectedBytes = Convert.FromBase64String(payload);
                byte[] plainBytes = ProtectedData.Unprotect(
                    protectedBytes, Entropy, DataProtectionScope.CurrentUser);

                return Encoding.UTF8.GetString(plainBytes);
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "Не удалось расшифровать имя студента. DPAPI привязывает защищённые " +
                    "имена к той учётной записи Windows, в которой они были сохранены. " +
                    "Откройте базу под исходной учётной записью Windows.",
                    ex);
            }
        }
    }
}
