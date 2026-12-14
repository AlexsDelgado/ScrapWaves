using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MetaProgressionBalanceProfile))]
public sealed class MetaProgressionBalanceProfileEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        DrawBonuses("_stats", "Stats: % added per rank", false);
        EditorGUILayout.Space();
        DrawBonuses("_items", "Items: % compounded per rank", true);
        serializedObject.ApplyModifiedProperties();
    }

    private void DrawBonuses(string propertyName, string heading, bool items)
    {
        EditorGUILayout.LabelField(heading, EditorStyles.boldLabel);
        var entries = serializedObject.FindProperty(propertyName);
        for (int i = 0; i < entries.arraySize; i++)
        {
            var row = entries.GetArrayElementAtIndex(i);
            string label;
            if (items)
            {
                var item = row.FindPropertyRelative("Item").objectReferenceValue as PassiveItemData;
                label = item != null ? item.DisplayName : "Missing item";
            }
            else
            {
                var stat = (StatType)row.FindPropertyRelative("Stat").intValue;
                label = ObjectNames.NicifyVariableName(stat.ToString());
            }

            EditorGUILayout.PropertyField(row.FindPropertyRelative("PercentPerRank"), new GUIContent(label));
        }
    }
}
