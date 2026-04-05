using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// In-game debug console that displays Lua print() output as an overlay.
/// Toggle with backtick (`) key. Starts visible by default.
/// </summary>
public class LuaConsole : MonoBehaviour
{
    [SerializeField] private int maxLines = 50;

    private bool _visible = false;
    private Vector2 _scrollPos;
    private readonly List<string> _lines = new List<string>();

    private void OnEnable()
    {
        if (LuaRuntime.Instance != null)
            LuaRuntime.Instance.OnPrint += OnLuaPrint;
    }

    private void OnDisable()
    {
        if (LuaRuntime.Instance != null)
            LuaRuntime.Instance.OnPrint -= OnLuaPrint;
    }

    private void OnLuaPrint(string message)
    {
        _lines.Add(message);
        if (_lines.Count > maxLines)
            _lines.RemoveAt(0);

        // Auto-scroll to bottom
        _scrollPos.y = float.MaxValue;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.backquoteKey.wasPressedThisFrame)
            _visible = !_visible;
    }

    private void OnGUI()
    {
        if (!_visible) return;

        float width = Screen.width * 0.5f;
        float height = Screen.height * 0.4f;
        Rect windowRect = new Rect(10, Screen.height - height - 10, width, height);

        GUI.Box(windowRect, "");

        GUILayout.BeginArea(new Rect(windowRect.x + 5, windowRect.y + 5, width - 10, height - 10));

        GUILayout.BeginHorizontal();
        GUILayout.Label("<b>Lua Console</b>", new GUIStyle(GUI.skin.label) { richText = true });
        GUILayout.FlexibleSpace();
        if (GUILayout.Button("Clear", GUILayout.Width(50)))
        {
            _lines.Clear();
            LuaRuntime.Instance?.ClearConsole();
        }
        GUILayout.EndHorizontal();

        _scrollPos = GUILayout.BeginScrollView(_scrollPos, GUILayout.ExpandHeight(true));
        foreach (string line in _lines)
        {
            GUIStyle style = new GUIStyle(GUI.skin.label)
            {
                wordWrap = true,
                richText = false,
                fontSize = 14
            };

            if (line.Contains("[Lua Runtime Error]") || line.Contains("[Lua Syntax Error]"))
                style.normal.textColor = Color.red;
            else
                style.normal.textColor = Color.white;

            GUILayout.Label(line, style);
        }
        GUILayout.EndScrollView();

        GUILayout.EndArea();
    }
}
