/// <summary>
/// Data class matching the manifest.json format for an experience.
/// </summary>
[System.Serializable]
public class ExperienceManifest
{
    public string name;
    public string description;
    public string author;
    public string version;
    public string entry;

    /// <summary>Folder name under experiences/ (e.g. "skull_demo")</summary>
    [System.NonSerialized]
    public string folderId;
}
