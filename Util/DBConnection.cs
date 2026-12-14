using System;
using System.Data;
using Microsoft.Data.SqlClient;

namespace MatchArena.Util
{
    public static class DBConnection
    {
        private static readonly object _lockObject = new object();
        public static SqlConnection? connection;

        public static SqlConnection GetConnection()
        {
            lock (_lockObject)
            {
                if (connection == null ||
                    connection.State == ConnectionState.Broken ||
                    connection.State == ConnectionState.Closed)
                {
                    connection?.Dispose();
                    connection = new SqlConnection(
                        PropertyUtil.GetPropertyString());
                    connection.Open();
                }

                return connection;
            }
        }

        public static SqlConnection getConnection()
        {
            return GetConnection();
        }

        public static void CloseConnection(SqlConnection connectionToClose)
        {
            ArgumentNullException.ThrowIfNull(connectionToClose);
            lock (_lockObject)
            {
                connectionToClose.Dispose();
                if (ReferenceEquals(connection, connectionToClose))
                    connection = null;
            }
        }

        public static void closeConnection()
        {
            lock (_lockObject)
            {
                if (connection == null)
                    return;

                connection.Dispose();
                connection = null;
            }
        }
    }
}
