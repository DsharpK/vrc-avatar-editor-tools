using System;
using UnityEditor;
using UnityEngine;

namespace Dkei.ShaderConverter
{
    /// <summary>프리셋 에셋 인스펙터: 항목을 검색하고, 켜고 끄고, 값을 고칠 수 있다.</summary>
    [CustomEditor(typeof(DkeiMaterialPreset))]
    public class DkeiMaterialPresetEditor : Editor
    {
        string _search = "";
        bool _onlyEnabled;

        public override void OnInspectorGUI()
        {
            var p = (DkeiMaterialPreset)target;
            var evt = Event.current.type;
            if (evt != EventType.Layout && evt != EventType.Repaint) Undo.RecordObject(p, "프리셋 편집");

            EditorGUI.BeginChangeCheck();

            EditorGUILayout.LabelField("설명");
            p.description = EditorGUILayout.TextArea(p.description ?? "", GUILayout.MinHeight(36));
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.TextField("기준 마테리얼", p.sourceMaterialPath ?? "");
                EditorGUILayout.TextField("기준 셰이더", p.sourceShaderName ?? "");
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField(string.Format("항목: 사용 {0} / 전체 {1}", p.EnabledCount, p.entries.Count), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("체크된 항목만 마테리얼에 적용됩니다. 대상 셰이더에 없는 프로퍼티는 자동으로 건너뜁니다.", MessageType.None);

            using (new EditorGUILayout.HorizontalScope())
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                _onlyEnabled = GUILayout.Toggle(_onlyEnabled, "사용 중만", GUILayout.Width(80));
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("보이는 항목 모두 켜기")) SetVisible(p, true);
                if (GUILayout.Button("보이는 항목 모두 끄기")) SetVisible(p, false);
                if (GUILayout.Button("텍스처 항목 끄기")) foreach (var e in p.entries) if (e.kind == DkeiMaterialPreset.PropKind.Texture) e.enabled = false;
            }

            EditorGUILayout.Space(4);
            int remove = -1;
            for (int i = 0; i < p.entries.Count; i++)
            {
                var e = p.entries[i];
                if (e == null || !Visible(e)) continue;

                using (new EditorGUILayout.HorizontalScope())
                {
                    e.enabled = EditorGUILayout.Toggle(e.enabled, GUILayout.Width(18));
                    EditorGUILayout.LabelField(new GUIContent(e.name, e.label), GUILayout.Width(210));
                    using (new EditorGUI.DisabledScope(!e.enabled))
                    {
                        switch (e.kind)
                        {
                            case DkeiMaterialPreset.PropKind.Color:
                                e.colorValue = EditorGUILayout.ColorField(GUIContent.none, e.colorValue, true, true, true);
                                break;
                            case DkeiMaterialPreset.PropKind.Vector:
                                e.vectorValue = EditorGUILayout.Vector4Field(GUIContent.none, e.vectorValue);
                                break;
                            case DkeiMaterialPreset.PropKind.Int:
                                e.intValue = EditorGUILayout.IntField(e.intValue);
                                break;
                            case DkeiMaterialPreset.PropKind.Texture:
                                e.textureValue = (Texture)EditorGUILayout.ObjectField(e.textureValue, typeof(Texture), false);
                                break;
                            default:
                                e.floatValue = EditorGUILayout.FloatField(e.floatValue);
                                break;
                        }
                    }
                    if (GUILayout.Button(new GUIContent("×", "이 항목을 프리셋에서 삭제"), GUILayout.Width(22))) remove = i;
                }
                if (!string.IsNullOrEmpty(e.label) && e.label != e.name)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Space(24);
                        GUILayout.Label(e.label, EditorStyles.miniLabel);
                    }
                }
            }
            if (remove >= 0) p.entries.RemoveAt(remove);

            if (EditorGUI.EndChangeCheck() || remove >= 0) EditorUtility.SetDirty(p);
        }

        bool Visible(DkeiMaterialPreset.Entry e)
        {
            if (_onlyEnabled && !e.enabled) return false;
            if (string.IsNullOrEmpty(_search)) return true;
            if (e.name != null && e.name.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return e.label != null && e.label.IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void SetVisible(DkeiMaterialPreset p, bool value)
        {
            foreach (var e in p.entries) if (e != null && Visible(e)) e.enabled = value;
        }
    }
}
