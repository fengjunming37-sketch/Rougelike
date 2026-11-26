using UnityEditor;
using UnityEngine;

/// <summary>
/// UIKeyBinding 检查器绘制：
/// 键位 / UI 预制体（下拉选择 UIcol 池配置里的 UI）/ 开关模式
/// </summary>
[CustomPropertyDrawer(typeof(UIKeyBinding))]
public class UIKeyBindingDrawer : PropertyDrawer
{
    public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
    {
        SerializedProperty keyProp = property.FindPropertyRelative("key");
        SerializedProperty indexProp = property.FindPropertyRelative("poolIndex");
        SerializedProperty toggleProp = property.FindPropertyRelative("toggle");

        float line = EditorGUIUtility.singleLineHeight;
        float gap = EditorGUIUtility.standardVerticalSpacing;
        Rect rect = new Rect(position.x, position.y, position.width, line);

        EditorGUI.BeginProperty(position, label, property);

        EditorGUI.PropertyField(rect, keyProp);
        rect.y += line + gap;
        DrawPrefabPopup(rect, property, indexProp);
        rect.y += line + gap;
        EditorGUI.PropertyField(rect, toggleProp);

        EditorGUI.EndProperty();
    }

    public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
    {
        float line = EditorGUIUtility.singleLineHeight;
        float gap = EditorGUIUtility.standardVerticalSpacing;
        return line * 3 + gap * 2;
    }

    // 下拉列出 UIcol 池配置里的 UI 预制体，选中后存池配置序号
    void DrawPrefabPopup(Rect rect, SerializedProperty property, SerializedProperty indexProp)
    {
        UIcol col = ResolveCol(property);

        if (col == null || col.poolSettings == null || col.poolSettings.Count == 0)
        {
            EditorGUI.LabelField(rect, "Prefab", "(UIcol 池配置为空，请先在 UIcol 里添加 UI 预制体)");
            indexProp.intValue = -1;
            return;
        }

        int count = col.poolSettings.Count;
        string[] options = new string[count + 1];
        options[0] = "(不生成)";
        for (int i = 0; i < count; i++)
        {
            UIPoolSetting setting = col.poolSettings[i];
            string uiName = setting != null && setting.prefab != null ? setting.prefab.name : "(空)";
            options[i + 1] = "[" + i + "] " + uiName;
        }

        int current = indexProp.intValue + 1;
        if (current < 0 || current >= options.Length) current = 0;

        int picked = EditorGUI.Popup(rect, "Prefab", current, options);
        indexProp.intValue = picked - 1;
    }

    // 取检查器目标身上的 UIcol 配置来源
    UIcol ResolveCol(SerializedProperty property)
    {
        UILinkTocol link = property.serializedObject.targetObject as UILinkTocol;
        return link != null ? link.UiCol : null;
    }
}
