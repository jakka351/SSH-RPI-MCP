using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace RpiSshMcp.Core
{
    /// <summary>
    /// Loads/saves connection profiles as JSON in %APPDATA%\RpiSshMcp\profiles.json.
    /// Shared by the GUI (writes) and the MCP server (reads).
    /// </summary>
    public static class ProfileStore
    {
        private static readonly object Gate = new object();

        public static List<ConnectionProfile> Load()
        {
            lock (Gate)
            {
                try
                {
                    if (!File.Exists(AppPaths.ProfilesPath))
                        return new List<ConnectionProfile>();

                    string json = File.ReadAllText(AppPaths.ProfilesPath, Encoding.UTF8);
                    var ser = new JavaScriptSerializer();
                    var list = ser.Deserialize<List<ConnectionProfile>>(json);
                    return list ?? new List<ConnectionProfile>();
                }
                catch (Exception ex)
                {
                    Logger.Error("Failed to load profiles", ex);
                    return new List<ConnectionProfile>();
                }
            }
        }

        public static void Save(List<ConnectionProfile> profiles)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppPaths.DataDir);
                var ser = new JavaScriptSerializer();
                File.WriteAllText(AppPaths.ProfilesPath, ser.Serialize(profiles), Encoding.UTF8);
            }
        }

        /// <summary>Find by name (case-insensitive). Null name returns the first profile.</summary>
        public static ConnectionProfile Get(string name)
        {
            var all = Load();
            if (all.Count == 0) return null;
            if (string.IsNullOrEmpty(name)) return all[0];
            return all.FirstOrDefault(p =>
                string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        public static void Upsert(ConnectionProfile profile)
        {
            var all = Load();
            int idx = all.FindIndex(p =>
                string.Equals(p.Name, profile.Name, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0) all[idx] = profile;
            else all.Add(profile);
            Save(all);
        }

        public static void Delete(string name)
        {
            var all = Load();
            all.RemoveAll(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
            Save(all);
        }
    }
}
