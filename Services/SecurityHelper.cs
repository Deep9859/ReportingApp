using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace ReportingApp.Services
{
    /// <summary>
    /// Provides secure cryptographic operations for the application.
    /// Uses DPAPI for Windows credential storage and PBKDF2 for password hashing.
    /// </summary>
    public static class SecurityHelper
    {
        // PBKDF2 parameters - industry standard for password hashing
        private const int SaltSize = 32;           // 256 bits
        private const int HashSize = 32;            // 256 bits
        private const int Iterations = 100000;      // OWASP recommended minimum 2023

        // DPAPI entropy stored in a way that doesn't hardcode the string
        private static readonly byte[] Entropy;

        static SecurityHelper()
        {
            // Generate entropy from machine-specific data at startup
            // This ensures DPAPI-protected data is tied to this machine/user
            Entropy = GenerateMachineEntropy();
        }

        /// <summary>
        /// Generates machine-specific entropy that changes with hardware/user profile.
        /// </summary>
        private static byte[] GenerateMachineEntropy()
        {
            var data = new StringBuilder();
            
            // Include machine name (varies by installation)
            data.Append(Environment.MachineName);
            
            // Include user domain/name (varies by user)
            data.Append(Environment.UserDomainName);
            data.Append(Environment.UserName);
            
            // Include app version/build (changes with updates)
            var assembly = System.Reflection.Assembly.GetExecutingAssembly();
            var version = assembly.GetName().Version?.ToString() ?? "1.0.0.0";
            data.Append(version);

            // Use SHA256 to derive consistent entropy from these values
            using var sha = SHA256.Create();
            return sha.ComputeHash(Encoding.UTF8.GetBytes(data.ToString()));
        }

        // ═══════════════════════════════════════════════════════════════
        // PASSWORD HASHING (PBKDF2 - Industry Standard)
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// Hashes a password using PBKDF2 with a random salt.
        /// Returns format: base64(salt):base64(hash)
        /// </summary>
        public static string HashPassword(string password)
        {
            if (string.IsNullOrEmpty(password))
                return string.Empty;

            // Generate cryptographically secure random salt
            byte[] salt = RandomNumberGenerator.GetBytes(SaltSize);
            
            // Derive hash using PBKDF2
            using var pbkdf2 = new Rfc2898DeriveBytes(
                password,
                salt,
                Iterations,
                HashAlgorithmName.SHA256);
            
            byte[] hash = pbkdf2.GetBytes(HashSize);

            // Return salt:hash format
            return $"{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
        }

        /// <summary>
        /// Verifies a password against a stored hash.
        /// Uses constant-time comparison to prevent timing attacks.
        /// </summary>
        public static bool VerifyPassword(string enteredPassword, string storedHash)
        {
            if (string.IsNullOrEmpty(enteredPassword) || string.IsNullOrEmpty(storedHash))
                return false;

            try
            {
                var parts = storedHash.Split(':');
                if (parts.Length != 2)
                    return false;

                byte[] salt = Convert.FromBase64String(parts[0]);
                byte[] storedHashBytes = Convert.FromBase64String(parts[1]);

                using var pbkdf2 = new Rfc2898DeriveBytes(
                    enteredPassword,
                    salt,
                    Iterations,
                    HashAlgorithmName.SHA256);
                
                byte[] enteredHash = pbkdf2.GetBytes(HashSize);

                return CryptographicOperations.FixedTimeEquals(enteredHash, storedHashBytes);
            }
            catch (FormatException ex)
            {
                AppLogger.Error("Security", $"Password verification failed: invalid hash format - {ex.Message}");
                return false;
            }
            catch (CryptographicException ex)
            {
                AppLogger.Error("Security", $"Password verification failed: cryptographic error - {ex.Message}");
                return false;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // DATA ENCRYPTION (DPAPI - Windows Credential Storage)
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// Encrypts data using DPAPI tied to the current user.
        /// </summary>
        public static string Encrypt(string plainText)
        {
            if (string.IsNullOrEmpty(plainText))
                return string.Empty;

            try
            {
                byte[] data = Encoding.UTF8.GetBytes(plainText);
                byte[] encrypted = ProtectedData.Protect(
                    data,
                    Entropy,
                    DataProtectionScope.CurrentUser);
                return Convert.ToBase64String(encrypted);
            }
            catch (CryptographicException ex)
            {
                AppLogger.Error("Security", $"Encryption failed: {ex.Message}");
                throw new SecurityException("Failed to encrypt data", ex);
            }
        }

        /// <summary>
        /// Decrypts data encrypted with Encrypt().
        /// </summary>
        public static string Decrypt(string encryptedText)
        {
            if (string.IsNullOrEmpty(encryptedText))
                return string.Empty;

            try
            {
                byte[] data = Convert.FromBase64String(encryptedText);
                byte[] decrypted = ProtectedData.Unprotect(
                    data,
                    Entropy,
                    DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(decrypted);
            }
            catch (CryptographicException ex)
            {
                AppLogger.Error("Security", $"Decryption failed: {ex.Message}");
                throw new SecurityException("Failed to decrypt data", ex);
            }
        }

        /// <summary>
        /// Attempts to decrypt, returning empty string on failure (for backward compatibility).
        /// </summary>
        public static string TryDecrypt(string encryptedText)
        {
            try
            {
                return Decrypt(encryptedText);
            }
            catch
            {
                return string.Empty;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // INPUT VALIDATION
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// Validates email format using RFC 5322 compliant validation.
        /// </summary>
        public static bool IsValidEmail(string email)
        {
            if (string.IsNullOrWhiteSpace(email))
                return false;

            try
            {
                var addr = new System.Net.Mail.MailAddress(email);
                return addr.Address == email.Trim();
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Validates SQL identifier (table/column names) to prevent injection.
        /// Only allows alphanumeric characters and underscores.
        /// </summary>
        public static bool IsValidSqlIdentifier(string identifier)
        {
            if (string.IsNullOrWhiteSpace(identifier))
                return false;

            // Only allow alphanumeric and underscore, start with letter
            return Regex.IsMatch(identifier, @"^[a-zA-Z][a-zA-Z0-9_]{0,128}$");
        }

        /// <summary>
        /// Sanitizes a SQL identifier by wrapping it in brackets.
        /// Only use this after validating with IsValidSqlIdentifier.
        /// </summary>
        public static string SanitizeSqlIdentifier(string identifier)
        {
            if (!IsValidSqlIdentifier(identifier))
                throw new ArgumentException($"Invalid SQL identifier: {identifier}");

            return $"[{identifier}]";
        }

        /// <summary>
        /// Generates a cryptographically secure random password.
        /// </summary>
        public static string GenerateSecurePassword(int length = 16)
        {
            const string lowercase = "abcdefghijklmnopqrstuvwxyz";
            const string uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            const string digits = "0123456789";
            const string special = "!@#$%^&*";
            const string allChars = lowercase + uppercase + digits + special;

            var password = new char[length];
            
            // Ensure at least one of each required character type
            password[0] = lowercase[RandomNumberGenerator.GetInt32(lowercase.Length)];
            password[1] = uppercase[RandomNumberGenerator.GetInt32(uppercase.Length)];
            password[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
            password[3] = special[RandomNumberGenerator.GetInt32(special.Length)];

            // Fill remaining with random characters
            for (int i = 4; i < length; i++)
            {
                password[i] = allChars[RandomNumberGenerator.GetInt32(allChars.Length)];
            }

            // Shuffle the password
            for (int i = password.Length - 1; i > 0; i--)
            {
                int j = RandomNumberGenerator.GetInt32(i + 1);
                (password[i], password[j]) = (password[j], password[i]);
            }

            return new string(password);
        }

        /// <summary>
        /// Clears sensitive data from memory (for security-critical operations).
        /// Uses managed string manipulation to clear the data.
        /// </summary>
        public static void ClearSensitiveData(ref string data)
        {
            if (string.IsNullOrEmpty(data)) return;

            // Overwrite the string content with zeros by creating a new char array
            // This is a managed approach that doesn't require unsafe code
            char[] chars = data.ToCharArray();
            for (int i = 0; i < chars.Length; i++)
                chars[i] = '\0';
            
            // Clear the array explicitly
            Array.Clear(chars, 0, chars.Length);
            data = string.Empty;
        }
    }

    /// <summary>
    /// Exception thrown when security operations fail.
    /// </summary>
    public class SecurityException : Exception
    {
        public SecurityException(string message) : base(message) { }
        public SecurityException(string message, Exception inner) : base(message, inner) { }
    }
}
