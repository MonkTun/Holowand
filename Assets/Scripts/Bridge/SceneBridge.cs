using MoonSharp.Interpreter;
using UnityEngine;

/// <summary>
/// Lua bindings for scene/experience management:
///   holo.load_scene(name)   — loads experience by folder name, using manifest entry point
///   holo.list_scenes()      — returns a table of available experiences [{name, id, description, author}]
/// </summary>
public static class SceneBridge
{
    private static Script _script;

    public static void Register(Script script, Table holo)
    {
        _script = script;
        holo["load_scene"] = (System.Action<string>)LoadScene;
        holo["list_scenes"] = DynValue.NewCallback((ctx, args) =>
        {
            return ListScenes();
        });
    }

    private static void LoadScene(string experienceName)
    {
        if (LuaScriptBehaviour.Instance == null)
        {
            Debug.LogError("[Lua] holo.load_scene: no LuaScriptBehaviour found");
            return;
        }

        // Defer to next frame so the current Lua call stack can finish
        LuaScriptBehaviour.Instance.StartCoroutine(LoadDeferred(experienceName));
    }

    private static System.Collections.IEnumerator LoadDeferred(string experienceName)
    {
        yield return null;

        // Use manifest entry point if available, otherwise default to main.lua
        string entry = "main.lua";
        if (ExperienceLoader.Instance != null)
        {
            var manifest = ExperienceLoader.Instance.GetManifest(experienceName);
            if (manifest != null)
                entry = manifest.entry;
        }

        LuaScriptBehaviour.Instance.LoadExperience(experienceName, entry);
    }

    private static DynValue ListScenes()
    {
        if (ExperienceLoader.Instance == null)
            return DynValue.NewTable(_script);

        var experiences = ExperienceLoader.Instance.Experiences;
        Table list = new Table(_script);

        for (int i = 0; i < experiences.Count; i++)
        {
            Table entry = new Table(_script);
            entry["id"] = experiences[i].folderId;
            entry["name"] = experiences[i].name;
            entry["description"] = experiences[i].description;
            entry["author"] = experiences[i].author;
            list.Append(DynValue.NewTable(entry));
        }

        return DynValue.NewTable(list);
    }
}
