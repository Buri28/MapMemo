// MyCoolMod/Networking/BeatSaver/BeatSaverClient.cs
using System;
using System.Collections;
using System.Diagnostics;
using BeatSaberMarkupLanguage;
using Mapmemo.Models;
using Newtonsoft.Json;
using UnityEngine.Networking;

namespace Mapmemo.Networking
{
    public class BeatSaverClient
    {
        private const string BaseUrl = "https://api.beatsaver.com/maps/hash/";

        public static BeatSaverClient Instance { get; } = new BeatSaverClient();

        public IEnumerator GetMapInfoFromLevelHash(
            string levelHash,
            Action<BeatSaverMap, string> onSuccess,
            Action<string> onError)
        {

            if (string.IsNullOrEmpty(levelHash))
            {
                onError?.Invoke("Invalid levelHash format.");
                yield break;
            }

            string url = BaseUrl + levelHash;
            // UnityEngine.Debug.Log("BeatSaverClient: Requesting URL: " + url);
            using var www = UnityWebRequest.Get(url);
            www.timeout = 30;
            yield return www.SendWebRequest();
            // UnityEngine.Debug.Log("BeatSaverClient: Received response from URL: " + url);
            if (www.result == UnityWebRequest.Result.Success)
            {
                string json = www.downloadHandler.text;
                // UnityEngine.Debug.Log("BeatSaverClient: Received response from URL: " + json);
                BeatSaverMap map;
                try
                {
                    map = JsonConvert.DeserializeObject<BeatSaverMap>(json);
                }
                catch (JsonException)
                {
                    onError?.Invoke("Failed to parse BeatSaver map data.");
                    yield break;
                }
                // 中身の無い結果（id・stats が null）は失敗として扱う。保存するとその曲のペンの更新と編集画面が止まるため
                if (map == null || string.IsNullOrEmpty(map.id) || map.stats == null)
                {
                    onError?.Invoke("BeatSaver returned no map data.");
                    yield break;
                }
                onSuccess?.Invoke(map, url);
            }
            else
            {
                // UnityEngine.Debug.Log("BeatSaverClient: error: " + www.error);
                onError?.Invoke(www.error);
            }
        }

        // public static string ExtractHash(string levelId)
        // {
        //     const string prefix = "custom_level_";
        //     if (levelId.StartsWith(prefix) && levelId.Length > prefix.Length)
        //     {
        //         return levelId.Substring(prefix.Length);
        //     }
        //     return null;
        // }
    }
}

