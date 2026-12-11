using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(DebugAdvancementTool))]
public sealed class DebugAdvancementToolEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        SaveManager save = SaveManager.Instance;
        if (!Application.isPlaying || save == null)
        {
            EditorGUILayout.HelpBox("Enter Play Mode in TitleScreen to test an advancement.", MessageType.Info);
            return;
        }

        var tool = (DebugAdvancementTool)target;
        EditorGUILayout.LabelField("Current advancement", new VictoryTier(save.TotalEscapes).Level.ToString());
        EditorGUILayout.HelpBox(
            "Applies to the next run. Test progression stays in memory until you use saved progress or exit Play Mode.",
            MessageType.Info);
        if (GUILayout.Button("Apply for next run"))
            tool.Apply(save);
        if (GUILayout.Button("Use saved progress"))
            tool.Clear(save);
    }
}
