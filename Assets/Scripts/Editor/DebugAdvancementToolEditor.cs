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
            "Applies to the next run. Test escapes and run-end rewards are not saved. Use saved progress to end the override.",
            MessageType.Info);
        if (GUILayout.Button("Apply for next run"))
            tool.Apply(save);
        if (GUILayout.Button("Use saved progress"))
            tool.Clear(save);
    }
}
