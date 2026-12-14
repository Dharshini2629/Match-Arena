using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace MatchArena.Util
{
    public static class PropertyUtil
    {
        public static string GetPropertyString()
        {
            string propertiesPath = Path.Combine(
                AppContext.BaseDirectory,
                "config",
                "db.properties");
            string jsonPath = Path.Combine(
                AppContext.BaseDirectory,
                "Configuration",
                "dbsettings.json");

            Dictionary<string, string> properties;
            if (File.Exists(propertiesPath))
            {
                properties = ReadLegacyProperties(propertiesPath);
                if (properties.Count == 0 && File.Exists(jsonPath))
                    properties = ReadJsonProperties(jsonPath);
            }
            else if (File.Exists(jsonPath))
            {
                properties = ReadJsonProperties(jsonPath);
            }
            else
            {
                throw new FileNotFoundException(
                    "Database configuration was not found. Expected " +
                    "config/db.properties or Configuration/dbsettings.json.",
                    propertiesPath);
            }

            string[] requiredProperties =
            {
                "hostname",
                "database",
                "username",
                "password",
                "port",
                "authentication"
            };
            string[] missingProperties = requiredProperties
                .Where(key => !properties.ContainsKey(key))
                .ToArray();

            if (missingProperties.Length > 0)
            {
                throw new InvalidOperationException(
                    "Missing database configuration: " +
                    string.Join(", ", missingProperties));
            }

            if (string.IsNullOrWhiteSpace(properties["hostname"]) ||
                string.IsNullOrWhiteSpace(properties["database"]))
            {
                throw new InvalidOperationException(
                    "Database hostname and database name are required.");
            }

            int? port = null;
            if (!string.IsNullOrWhiteSpace(properties["port"]))
            {
                if (!int.TryParse(properties["port"], out int parsedPort) ||
                    parsedPort < 1 ||
                    parsedPort > 65535)
                {
                    throw new InvalidOperationException(
                        "Database port must be blank for local connections " +
                        "or between 1 and 65535.");
                }

                port = parsedPort;
            }

            bool useWindowsAuthentication = string.Equals(
                properties["authentication"],
                "Windows",
                StringComparison.OrdinalIgnoreCase);
            if (!useWindowsAuthentication &&
                !string.Equals(
                    properties["authentication"],
                    "Sql",
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Authentication must be Windows or Sql.");
            }

            if (!useWindowsAuthentication &&
                (string.IsNullOrWhiteSpace(properties["username"]) ||
                 string.IsNullOrWhiteSpace(properties["password"])))
            {
                throw new InvalidOperationException(
                    "SQL authentication requires a username and password.");
            }

            bool trustServerCertificate =
                properties.TryGetValue(
                    "trustServerCertificate",
                    out string? trustValue) &&
                bool.TryParse(trustValue, out bool trust) &&
                trust;

            SqlConnectionStringBuilder builder =
                new SqlConnectionStringBuilder
                {
                    DataSource = port.HasValue
                        ? properties["hostname"] + "," + port.Value
                        : properties["hostname"],
                    InitialCatalog = properties["database"],
                    IntegratedSecurity = useWindowsAuthentication,
                    Encrypt = true,
                    TrustServerCertificate = trustServerCertificate,
                    PersistSecurityInfo = false,
                    Pooling = true
                };

            if (!useWindowsAuthentication)
            {
                builder.UserID = properties["username"];
                builder.Password = properties["password"];
            }

            return builder.ConnectionString;
        }

        public static string getPropertyString()
        {
            return GetPropertyString();
        }

        private static Dictionary<string, string> ReadJsonProperties(
            string filePath)
        {
            try
            {
                using JsonDocument document =
                    JsonDocument.Parse(File.ReadAllText(filePath));
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new InvalidOperationException(
                        "Database configuration must be a JSON object.");
                }

                Dictionary<string, string> properties =
                    new Dictionary<string, string>(
                        StringComparer.OrdinalIgnoreCase);
                foreach (JsonProperty property in
                         document.RootElement.EnumerateObject())
                {
                    properties[property.Name] = property.Value.ValueKind switch
                    {
                        JsonValueKind.String =>
                            property.Value.GetString() ?? string.Empty,
                        JsonValueKind.Number =>
                            property.Value.GetRawText(),
                        JsonValueKind.True => bool.TrueString,
                        JsonValueKind.False => bool.FalseString,
                        JsonValueKind.Null => string.Empty,
                        _ => throw new InvalidOperationException(
                            "Database configuration values must be scalar.")
                    };
                }

                return properties;
            }
            catch (JsonException exception)
            {
                throw new InvalidOperationException(
                    "Database configuration JSON is invalid.",
                    exception);
            }
        }

        private static Dictionary<string, string> ReadLegacyProperties(
            string filePath)
        {
            Dictionary<string, string> properties =
                new Dictionary<string, string>(
                    StringComparer.OrdinalIgnoreCase);

            foreach (string line in File.ReadAllLines(filePath))
            {
                string trimmed = line.Trim();
                if (string.IsNullOrWhiteSpace(trimmed) ||
                    trimmed.StartsWith("#", StringComparison.Ordinal))
                {
                    continue;
                }

                string[] parts = trimmed.Split('=', 2);
                if (parts.Length == 2)
                    properties[parts[0].Trim()] = parts[1].Trim();
            }

            return properties;
        }
    }
}
