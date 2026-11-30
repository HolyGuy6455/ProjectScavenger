using Scavenger.UI;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(CharacterExpressionDatabase))]
public class CharacterExpressionDatabaseEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var db = (CharacterExpressionDatabase)target;
        int profileCount = db != null && db.profiles != null ? db.profiles.Count : 0;

        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField($"등록된 캐릭터/NPC 프로필: {profileCount}개", EditorStyles.boldLabel);
        if (GUILayout.Button("표정 미리보기 창 열기 (Expression Previewer)", GUILayout.Height(28f)))
        {
            CharacterExpressionPreviewWindow.Open(db);
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(6f);
        DrawDefaultInspector();
    }
}
