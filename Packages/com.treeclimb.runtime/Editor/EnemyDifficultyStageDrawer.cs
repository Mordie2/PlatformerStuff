using UnityEditor;
using UnityEngine;

namespace TreeClimb.Editor
{
    [CustomPropertyDrawer(typeof(EnemyDifficultyStage))]
    public class EnemyDifficultyStageDrawer : PropertyDrawer
    {
        public override float GetPropertyHeight(SerializedProperty property, GUIContent label) =>
            (property.isExpanded ? 6 : 1) * (EditorGUIUtility.singleLineHeight + 3);
        public override void OnGUI(Rect rect, SerializedProperty property, GUIContent label)
        {
            EditorGUI.BeginProperty(rect, label, property);
            var score = property.FindPropertyRelative("minimumScore");
            var chance = property.FindPropertyRelative("enemyChance");
            rect.height = EditorGUIUtility.singleLineHeight;
            if (score == null || chance == null) { EditorGUI.LabelField(rect, "Empty stage"); EditorGUI.EndProperty(); return; }
            property.isExpanded = EditorGUI.Foldout(rect, property.isExpanded,
                new GUIContent(score.intValue + "+ score  |  " + (chance.floatValue * 100f).ToString("0.#") + "% enemies"), true);
            if (property.isExpanded)
            {
                EditorGUI.indentLevel++;
                rect.y += rect.height + 3; EditorGUI.PropertyField(rect, score, new GUIContent("Min Score"));
                rect.y += rect.height + 3; chance.floatValue = EditorGUI.Slider(rect, "Chance (%)", chance.floatValue * 100, 0, 100) / 100f;
                foreach (string name in new[] { "staticWeight", "movingWeight", "shootingWeight" })
                {
                    rect.y += rect.height + 3;
                    var weight = property.FindPropertyRelative(name);
                    EditorGUI.PropertyField(rect, weight);
                }
                EditorGUI.indentLevel--;
            }
            EditorGUI.EndProperty();
        }
    }
}
