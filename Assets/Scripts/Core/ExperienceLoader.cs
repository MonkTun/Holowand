using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Scans StreamingAssets/experiences/ for experience folders with manifest.json files.
/// Provides a list of available experiences and can load them by folder name.
/// </summary>
public class ExperienceLoader : MonoBehaviour
{
    private static ExperienceLoader _instance;
    public static ExperienceLoader Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<ExperienceLoader>();
            return _instance;
        }
    }

    private readonly List<ExperienceManifest> _experiences = new List<ExperienceManifest>();

    public IReadOnlyList<ExperienceManifest> Experiences => _experiences;

    private void Awake()
    {
        _instance = this;
        ScanExperiences();
    }

    /// <summary>
    /// Scans the experiences directory and parses all manifest.json files.
    /// </summary>
    public void ScanExperiences()
    {
        _experiences.Clear();

        string experiencesDir = Path.Combine(Application.streamingAssetsPath, "experiences");
        if (!Directory.Exists(experiencesDir))
        {
            Debug.LogWarning("[ExperienceLoader] No experiences directory found at: " + experiencesDir);
            return;
        }

        foreach (string dir in Directory.GetDirectories(experiencesDir))
        {
            string manifestPath = Path.Combine(dir, "manifest.json");
            if (!File.Exists(manifestPath)) continue;

            try
            {
                string json = File.ReadAllText(manifestPath);
                ExperienceManifest manifest = JsonUtility.FromJson<ExperienceManifest>(json);
                manifest.folderId = Path.GetFileName(dir);

                // Default entry point if not specified
                if (string.IsNullOrEmpty(manifest.entry))
                    manifest.entry = "main.lua";

                _experiences.Add(manifest);
                Debug.Log($"[ExperienceLoader] Found: {manifest.name} ({manifest.folderId})");
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[ExperienceLoader] Failed to parse manifest in {dir}: {ex.Message}");
            }
        }

        Debug.Log($"[ExperienceLoader] {_experiences.Count} experience(s) available");
    }

    /// <summary>
    /// Returns the manifest for an experience by folder name, or null if not found.
    /// </summary>
    public ExperienceManifest GetManifest(string folderId)
    {
        foreach (var m in _experiences)
        {
            if (m.folderId == folderId) return m;
        }
        return null;
    }
}
