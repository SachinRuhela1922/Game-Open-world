using System.IO;
using UnityEngine;

namespace OpenWorldDriver
{
    [System.Serializable]
    public class SaveData
    {
        public float px, py, pz;
        public float yaw;
        public float timeOfDay = 9f;
        public int weatherState;
        public string savedAt;
    }

    /// <summary>Local JSON save file in %USERPROFILE%\AppData\LocalLow\&lt;company&gt;\&lt;product&gt;\savegame.json</summary>
    public static class SaveSystem
    {
        /// <summary>Set by the main menu: true = "Play" (new drive), false = "Continue".</summary>
        public static bool StartNewGame;

        static string FilePath
        {
            get { return Path.Combine(Application.persistentDataPath, "savegame.json"); }
        }

        public static bool HasSave
        {
            get { return File.Exists(FilePath); }
        }

        public static void Save(SaveData data)
        {
            try
            {
                data.savedAt = System.DateTime.Now.ToString("yyyy-MM-dd HH:mm");
                File.WriteAllText(FilePath, JsonUtility.ToJson(data, true));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Could not write save file: " + e.Message);
            }
        }

        public static SaveData Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(FilePath));
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Could not read save file: " + e.Message);
                return null;
            }
        }

        public static void Delete()
        {
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("Could not delete save file: " + e.Message);
            }
        }
    }
}
