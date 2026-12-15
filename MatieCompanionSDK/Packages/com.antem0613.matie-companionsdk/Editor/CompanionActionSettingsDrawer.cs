using Antem0613.MatieCoreSDK;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>
/// 行動の選び方（CompanionActionSettings）を、折りたたまずに一覧で表示する。
/// 1 行に 1 つの行動（重み・最小・最大）を並べ、Enabled が無効の間は値の行を無効にする
/// </summary>
[CustomPropertyDrawer(typeof(CompanionActionSettings))]
public class CompanionActionSettingsDrawer : PropertyDrawer
{
    static readonly (string field, string label, string unit)[] Rows =
    {
        ("idle", "待機", "秒"),
        ("sit", "座り", "秒"),
        ("walk", "歩き", "px"),
    };

    public override VisualElement CreatePropertyGUI(SerializedProperty property)
    {
        var root = new VisualElement();

        var enabled = property.FindPropertyRelative(nameof(CompanionActionSettings.enabled));
        root.Add(new PropertyField(enabled, "Enabled"));

        var table = new VisualElement();
        table.Add(CreateRow(new Label(string.Empty), new Label("Weight"), new Label("Min"), new Label("Max")));
        foreach (var (field, label, unit) in Rows)
        {
            var range = property.FindPropertyRelative(field);
            table.Add(CreateRow(
                new Label($"{label}（{unit}）"),
                Value(range, nameof(CompanionActionSettings.ActionRange.weight)),
                Value(range, nameof(CompanionActionSettings.ActionRange.min)),
                Value(range, nameof(CompanionActionSettings.ActionRange.max))));
        }
        root.Add(table);

        table.SetEnabled(enabled.boolValue);
        root.TrackPropertyValue(enabled, changed => table.SetEnabled(changed.boolValue));
        return root;
    }

    static VisualElement CreateRow(VisualElement label, params VisualElement[] values)
    {
        var row = new VisualElement { style = { flexDirection = FlexDirection.Row } };
        label.style.width = 90f;
        row.Add(label);
        foreach (var value in values)
        {
            value.style.flexGrow = 1f;
            value.style.flexBasis = 0f;
            row.Add(value);
        }
        return row;
    }

    static VisualElement Value(SerializedProperty range, string name)
    {
        var field = new PropertyField(range.FindPropertyRelative(name), string.Empty);
        field.style.marginRight = 4f;
        return field;
    }

    //IMGUI で描くインスペクター向け（同じ並びで描く）
    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        return EditorGUIUtility.singleLineHeight * (2 + Rows.Length) + EditorGUIUtility.standardVerticalSpacing * (1 + Rows.Length);
    }

    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        float line = EditorGUIUtility.singleLineHeight;
        float step = line + EditorGUIUtility.standardVerticalSpacing;
        var rect = new Rect(position.x, position.y, position.width, line);

        var enabled = property.FindPropertyRelative(nameof(CompanionActionSettings.enabled));
        EditorGUI.PropertyField(rect, enabled, new GUIContent("Enabled"));

        using (new EditorGUI.DisabledScope(!enabled.boolValue))
        {
            rect.y += step;
            DrawRow(rect, "", "Weight", "Min", "Max");
            foreach (var (field, rowLabel, unit) in Rows)
            {
                rect.y += step;
                var range = property.FindPropertyRelative(field);
                float labelWidth = 90f;
                EditorGUI.LabelField(new Rect(rect.x, rect.y, labelWidth, line), $"{rowLabel}（{unit}）");
                float cell = (rect.width - labelWidth) / 3f;
                string[] names =
                {
                    nameof(CompanionActionSettings.ActionRange.weight),
                    nameof(CompanionActionSettings.ActionRange.min),
                    nameof(CompanionActionSettings.ActionRange.max),
                };
                for (int i = 0; i < names.Length; i++)
                {
                    var cellRect = new Rect(rect.x + labelWidth + cell * i, rect.y, cell - 4f, line);
                    EditorGUI.PropertyField(cellRect, range.FindPropertyRelative(names[i]), GUIContent.none);
                }
            }
        }
    }

    static void DrawRow(Rect rect, string label, params string[] headers)
    {
        float labelWidth = 90f;
        EditorGUI.LabelField(new Rect(rect.x, rect.y, labelWidth, rect.height), label);
        float cell = (rect.width - labelWidth) / headers.Length;
        for (int i = 0; i < headers.Length; i++)
        {
            EditorGUI.LabelField(new Rect(rect.x + labelWidth + cell * i, rect.y, cell - 4f, rect.height), headers[i]);
        }
    }
}
