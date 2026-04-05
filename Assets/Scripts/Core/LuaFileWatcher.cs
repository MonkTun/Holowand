using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Watches .lua files under StreamingAssets for changes and triggers hot-reload
/// on all LuaScriptBehaviour instances referencing the changed file.
/// </summary>
public class LuaFileWatcher : MonoBehaviour
{
    [SerializeField] private float pollInterval = 0.5f;

    private readonly Dictionary<string, long> _fileTimestamps = new Dictionary<string, long>();
    private float _timer;

    private void Update()
    {
        _timer += Time.unscaledDeltaTime;
        if (_timer < pollInterval) return;
        _timer = 0f;

        CheckForChanges();
    }

    private void CheckForChanges()
    {
        string basePath = Application.streamingAssetsPath;
        if (!Directory.Exists(basePath)) return;

        string[] luaFiles = Directory.GetFiles(basePath, "*.lua", SearchOption.AllDirectories);

        foreach (string filePath in luaFiles)
        {
            long lastWrite = File.GetLastWriteTimeUtc(filePath).Ticks;

            if (_fileTimestamps.TryGetValue(filePath, out long stored))
            {
                if (lastWrite != stored)
                {
                    _fileTimestamps[filePath] = lastWrite;
                    OnFileChanged(filePath, basePath);
                }
            }
            else
            {
                _fileTimestamps[filePath] = lastWrite;
            }
        }
    }

    private void OnFileChanged(string fullPath, string basePath)
    {
        // Convert to relative path matching LuaScriptBehaviour.luaFilePath format
        string relativePath = fullPath.Substring(basePath.Length + 1).Replace('\\', '/');
        Debug.Log($"[Lua Hot-Reload] File changed: {relativePath}");

        // Find all LuaScriptBehaviour instances and reload matching ones
        var behaviours = FindObjectsByType<LuaScriptBehaviour>(FindObjectsSortMode.None);
        foreach (var behaviour in behaviours)
        {
            if (behaviour.FilePath == relativePath)
            {
                behaviour.Reload();
            }
        }
    }
}
