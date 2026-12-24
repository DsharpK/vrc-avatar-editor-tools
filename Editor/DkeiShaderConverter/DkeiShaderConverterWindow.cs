using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Dkei.ShaderConverter
{
    /// <summary>
    /// 여러 오브젝트의 마테리얼 셰이더를 한 번에 바꾸는 창.
    /// Tools/Dkei Custom Script/Shader Batch Converter (셰이더 일괄 변환)
    ///
    /// 1) 오브젝트·프리팹·마테리얼·폴더를 끌어다 놓는다
    /// 2) 변환 대상 셰이더 계열을 고른다 (기본: lilToon/YMR+ dskei)
    /// 3) 목록에서 바뀔 마테리얼을 확인하고 실행한다
    /// 렌더링 모드(불투명/컷아웃/반투명/투패스, 아웃라인 유무)는 변환 전 셰이더를 그대로 따라간다.
    /// </summary>
    public class DkeiShaderConverterWindow : EditorWindow
    {
        const string MenuPath = "Tools/Dkei Custom Script/Shader Batch Converter (셰이더 일괄 변환)";
        const string PrefTarget = "Dkei.ShaderConverter.Target";
        const string PrefPreset = "Dkei.ShaderConverter.Preset";
        const string PrefPlaced = "Dkei.ShaderConverter.Placed";
        const string DefaultTargetId = "family:lilToon/YMR+ dskei";

        [SerializeField] List<Object> _sources = new List<Object>();
        [SerializeField] bool _includeInactive = true;
        [SerializeField] bool _includeComponentRefs = true;
        [SerializeField] bool _onlyFromOriginal = true;
        [SerializeField] bool _includeSpecial = false;
        [SerializeField] bool _backup = true;
        [SerializeField] bool _applyPreset = false;
        [SerializeField] bool _presetOnAlreadyTarget = false;
        [SerializeField] DkeiMaterialPreset _preset;
        [SerializeField] string _targetId = "";
        [SerializeField] bool _showPresetCreate = false;
        [SerializeField] Material _presetSource;
        [SerializeField] string _newPresetName = "";
        [SerializeField] bool _presetCustomOnly = true;
        [SerializeField] bool _presetEnableTextures = false;
        [SerializeField] bool _showOnlyActionable = false;

        List<LilFamily> _families;
        List<ConvertTarget> _targets;
        string[] _targetLabels;
        int _targetIndex;

        readonly List<PlanItem> _plan = new List<PlanItem>();
        readonly HashSet<Material> _userDeselected = new HashSet<Material>();
        bool _dirty = true;
        Vector2 _srcScroll, _planScroll;
        string _lastResult = "";

        GUIStyle _dropStyle, _clipLabel;

        // ───────────────────────── 메뉴 ─────────────────────────

        [MenuItem(MenuPath)]
        static void OpenMenu()
        {
            Open();
        }

        public static DkeiShaderConverterWindow Open()
        {
            var w = GetWindow<DkeiShaderConverterWindow>(false, "셰이더 일괄 변환");
            w.minSize = new Vector2(780, 600);
            w.Show();
            w.PlaceOnFirstOpen();
            return w;
        }

        // 처음 열 때만 Unity 메인 창 가운데에 적당한 크기로 놓는다. 그 뒤로는 사용자가 둔 위치를 Unity 가 기억한다.
        void PlaceOnFirstOpen()
        {
            if (docked || EditorPrefs.GetBool(PrefPlaced, false)) return;
            var main = EditorGUIUtility.GetMainWindowPosition();
            float w = Mathf.Clamp(900f, minSize.x, Mathf.Max(minSize.x, main.width - 40f));
            float h = Mathf.Clamp(780f, minSize.y, Mathf.Max(minSize.y, main.height - 80f));
            position = new Rect(main.x + (main.width - w) * 0.5f, main.y + (main.height - h) * 0.5f, w, h);
            EditorPrefs.SetBool(PrefPlaced, true);
        }

        static bool _hierarchyPending;

        // GameObject/ 메뉴는 선택한 오브젝트마다 한 번씩 불리므로 한 번만 처리한다
        [MenuItem("GameObject/Dkei/셰이더 일괄 변환 창에 추가", false, 31)]
        static void AddFromHierarchy()
        {
            if (_hierarchyPending) return;
            _hierarchyPending = true;
            var objs = Selection.gameObjects;
            EditorApplication.delayCall += () =>
            {
                _hierarchyPending = false;
                Open().AddSources(objs);
            };
        }

        [MenuItem("Assets/Dkei/셰이더 일괄 변환 창에 추가", false, 1100)]
        static void AddFromProject()
        {
            Open().AddSources(Selection.objects);
        }

        // ───────────────────────── 상태 ─────────────────────────

        void OnEnable()
        {
            if (string.IsNullOrEmpty(_targetId)) _targetId = EditorPrefs.GetString(PrefTarget, DefaultTargetId);
            if (_preset == null)
            {
                var guid = EditorPrefs.GetString(PrefPreset, "");
                if (!string.IsNullOrEmpty(guid))
                    _preset = AssetDatabase.LoadAssetAtPath<DkeiMaterialPreset>(AssetDatabase.GUIDToAssetPath(guid));
            }
            _targets = null;
            _dirty = true;
        }

        void OnFocus()
        {
            _dirty = true;
        }

        void OnProjectChange()
        {
            _targets = null;
            _dirty = true;
            Repaint();
        }

        void OnHierarchyChange()
        {
            _dirty = true;
            Repaint();
        }

        void RefreshTargets()
        {
            _families = DkeiShaderConverterCore.FindFamilies();
            _targets = new List<ConvertTarget>();
            foreach (var f in _families) _targets.Add(new ConvertTarget { family = f });
            foreach (var guid in AssetDatabase.FindAssets("t:DkeiShaderMapProfile"))
            {
                var p = AssetDatabase.LoadAssetAtPath<DkeiShaderMapProfile>(AssetDatabase.GUIDToAssetPath(guid));
                if (p != null) _targets.Add(new ConvertTarget { profile = p });
            }

            // 팝업은 '/' 를 하위 메뉴로 해석하므로 모양만 비슷한 글자로 바꿔 보여 준다
            _targetLabels = _targets.Select(t => t.Label.Replace("/", " \u2215 ")).ToArray();

            _targetIndex = _targets.FindIndex(t => t.Id == _targetId);
            if (_targetIndex < 0) _targetIndex = _targets.FindIndex(t => t.Id == DefaultTargetId);
            if (_targetIndex < 0) _targetIndex = _targets.FindIndex(t => t.family != null && !t.family.isOriginal);
            if (_targetIndex < 0 && _targets.Count > 0) _targetIndex = 0;
            if (_targetIndex >= 0) _targetId = _targets[_targetIndex].Id;
        }

        ConvertTarget CurrentTarget
        {
            get { return _targets != null && _targetIndex >= 0 && _targetIndex < _targets.Count ? _targets[_targetIndex] : null; }
        }

        public void AddSources(IEnumerable<Object> objects)
        {
            if (objects == null) return;
            foreach (var o in objects)
            {
                if (o == null || _sources.Contains(o)) continue;
                bool ok = o is GameObject || o is Material;
                if (!ok)
                {
                    var path = AssetDatabase.GetAssetPath(o);
                    ok = !string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path);
                }
                if (ok) _sources.Add(o);
            }
            _dirty = true;
            Repaint();
        }

        void RebuildPlan()
        {
            _dirty = false;
            _plan.Clear();
            _sources.RemoveAll(s => s == null);
            if (_targets == null) RefreshTargets();

            var target = CurrentTarget;
            var options = new ConvertOptions { onlyFromOriginal = _onlyFromOriginal, includeSpecial = _includeSpecial };
            var mats = DkeiShaderConverterCore.CollectMaterials(_sources, _includeInactive, _includeComponentRefs);
            foreach (var kv in mats)
            {
                var item = DkeiShaderConverterCore.Evaluate(kv.Key, kv.Value, target, options, _families);
                item.selected = IsSelectable(item) && !_userDeselected.Contains(item.material);
                _plan.Add(item);
            }
            _plan.Sort((a, b) =>
            {
                int c = ((int)a.status).CompareTo((int)b.status);
                if (c != 0) return c;
                return string.Compare(a.material != null ? a.material.name : "", b.material != null ? b.material.name : "", StringComparison.OrdinalIgnoreCase);
            });
        }

        bool PresetActive
        {
            get { return _applyPreset && _preset != null; }
        }

        bool IsSelectable(PlanItem item)
        {
            if (item.status == ItemStatus.Convertible) return true;
            return item.status == ItemStatus.AlreadyTarget && PresetActive && _presetOnAlreadyTarget;
        }

        // ───────────────────────── GUI ─────────────────────────

        void InitStyles()
        {
            if (_dropStyle == null)
            {
                _dropStyle = new GUIStyle(EditorStyles.helpBox) { alignment = TextAnchor.MiddleCenter, fontSize = 12 };
                _clipLabel = new GUIStyle(EditorStyles.label) { clipping = TextClipping.Clip, wordWrap = false };
            }
        }

        void OnGUI()
        {
            InitStyles();
            if (_targets == null) RefreshTargets();

            EditorGUILayout.Space(4);
            DrawSources();
            EditorGUILayout.Space(6);
            DrawSettings();
            EditorGUILayout.Space(6);
            DrawPreset();
            EditorGUILayout.Space(6);
            // 목록은 Layout 단계에서만 다시 만든다 (중간에 바꾸면 IMGUI 레이아웃이 어긋난다)
            if (_dirty && Event.current.type == EventType.Layout) RebuildPlan();
            DrawPlan();
            DrawRun();

            // 창 어디에 놓아도 받는다
            HandleDrop(new Rect(0, 0, position.width, position.height));
        }

        void HandleDrop(Rect rect)
        {
            var evt = Event.current;
            if (evt.type != EventType.DragUpdated && evt.type != EventType.DragPerform) return;
            if (!rect.Contains(evt.mousePosition)) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (evt.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                AddSources(DragAndDrop.objectReferences);
            }
            evt.Use();
        }

        void DrawSources()
        {
            EditorGUILayout.LabelField("1. 대상 오브젝트", EditorStyles.boldLabel);

            var rect = GUILayoutUtility.GetRect(0, 40, GUILayout.ExpandWidth(true));
            GUI.Box(rect, "오브젝트 · 프리팹 · 마테리얼 · 폴더를 여기(또는 창 아무 곳)에 끌어다 놓으세요", _dropStyle);
            HandleDrop(rect);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("현재 선택 항목 추가", GUILayout.Height(22))) AddSources(Selection.objects);
                using (new EditorGUI.DisabledScope(_sources.Count == 0))
                {
                    if (GUILayout.Button("목록 비우기", GUILayout.Width(100), GUILayout.Height(22)))
                    {
                        _sources.Clear();
                        _userDeselected.Clear();
                        _dirty = true;
                    }
                }
            }

            if (_sources.Count > 0)
            {
                float h = Mathf.Min(_sources.Count, 4) * 21f + 4f;
                _srcScroll = EditorGUILayout.BeginScrollView(_srcScroll, GUILayout.Height(h));
                int remove = -1;
                for (int i = 0; i < _sources.Count; i++)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(true))
                            EditorGUILayout.ObjectField(_sources[i], typeof(Object), true);
                        if (GUILayout.Button("×", GUILayout.Width(22))) remove = i;
                    }
                }
                EditorGUILayout.EndScrollView();
                if (remove >= 0)
                {
                    _sources.RemoveAt(remove);
                    _dirty = true;
                }
            }

            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                _includeInactive = EditorGUILayout.ToggleLeft("비활성 오브젝트 포함", _includeInactive, GUILayout.Width(170));
                _includeComponentRefs = EditorGUILayout.ToggleLeft(
                    new GUIContent("컴포넌트가 참조하는 마테리얼도 포함", "렌더러에 붙은 마테리얼뿐 아니라, 마테리얼 교체 메뉴 같은 컴포넌트가 들고 있는 마테리얼도 찾아 목록에 넣습니다."),
                    _includeComponentRefs);
            }
            if (EditorGUI.EndChangeCheck()) _dirty = true;
        }

        void DrawSettings()
        {
            EditorGUILayout.LabelField("2. 변환 설정", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (_targets.Count == 0)
                {
                    EditorGUILayout.HelpBox("변환 대상이 될 셰이더 계열을 찾지 못했습니다. lilToon 이 설치돼 있는지 확인하세요.", MessageType.Warning);
                }
                else
                {
                    _targetIndex = EditorGUILayout.Popup(new GUIContent("변환 대상 셰이더", "프로젝트에 있는 lilToon 계열(원본 + 커스텀)과 직접 만든 규칙 프로필이 나옵니다."), _targetIndex, _targetLabels);
                }
                if (GUILayout.Button(new GUIContent("다시 찾기", "셰이더 계열과 규칙 프로필 목록을 다시 읽습니다."), GUILayout.Width(80)))
                {
                    _targets = null;
                    RefreshTargets();
                    _dirty = true;
                }
            }

            var target = CurrentTarget;
            bool isFamily = target != null && target.family != null;
            using (new EditorGUI.DisabledScope(!isFamily))
            {
                _onlyFromOriginal = EditorGUILayout.ToggleLeft(
                    new GUIContent("원본 lilToon 마테리얼만 변환", "끄면 다른 lilToon 계열(예: lilToon/YMR+)을 쓰는 마테리얼도 대상 계열로 바꿉니다."),
                    _onlyFromOriginal);
                _includeSpecial = EditorGUILayout.ToggleLeft(
                    new GUIContent("특수 셰이더도 변환 (FakeShadow · Overlay · OutlineOnly · FurOnly · Multi)", "lilToon 의 \"_lil/\" 특수 셰이더입니다. YMR+ 는 이 셰이더들을 변환 대상에서 제외하도록 안내하므로 기본은 꺼 둡니다."),
                    _includeSpecial);
            }
            _backup = EditorGUILayout.ToggleLeft(
                new GUIContent("변환 전 .mat 원본 백업", "프로젝트 폴더의 " + DkeiShaderConverterCore.BackupFolderName + " (Assets 밖)에 복사해 둡니다. Unity 가 임포트하지 않으므로 프로젝트가 무거워지지 않습니다."),
                _backup);

            if (EditorGUI.EndChangeCheck())
            {
                if (CurrentTarget != null)
                {
                    _targetId = CurrentTarget.Id;
                    EditorPrefs.SetString(PrefTarget, _targetId);
                }
                _dirty = true;
            }
        }

        void DrawPreset()
        {
            EditorGUILayout.LabelField("3. 프리셋 (선택)", EditorStyles.boldLabel);

            EditorGUI.BeginChangeCheck();
            _applyPreset = EditorGUILayout.ToggleLeft("변환과 동시에 프리셋 적용", _applyPreset);
            using (new EditorGUI.DisabledScope(!_applyPreset))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    _preset = (DkeiMaterialPreset)EditorGUILayout.ObjectField("프리셋", _preset, typeof(DkeiMaterialPreset), false);
                    if (_preset != null)
                        GUILayout.Label(string.Format("사용 {0} / 전체 {1} 항목", _preset.EnabledCount, _preset.entries.Count), EditorStyles.miniLabel, GUILayout.Width(150));
                }
                _presetOnAlreadyTarget = EditorGUILayout.ToggleLeft(
                    new GUIContent("이미 대상 셰이더인 마테리얼에도 프리셋 적용", "셰이더는 그대로 두고 프리셋 값만 덮어씁니다. 목록에서 해당 마테리얼을 체크할 수 있게 됩니다."),
                    _presetOnAlreadyTarget);
                if (_applyPreset && _preset == null)
                    EditorGUILayout.HelpBox("프리셋을 지정하세요. 아래에서 마테리얼로부터 새로 만들 수도 있습니다.", MessageType.Info);
            }
            if (EditorGUI.EndChangeCheck())
            {
                var path = _preset != null ? AssetDatabase.GetAssetPath(_preset) : "";
                EditorPrefs.SetString(PrefPreset, string.IsNullOrEmpty(path) ? "" : AssetDatabase.AssetPathToGUID(path));
                _dirty = true;
            }

            _showPresetCreate = EditorGUILayout.Foldout(_showPresetCreate, "마테리얼에서 새 프리셋 만들기", true);
            if (_showPresetCreate)
            {
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUI.BeginChangeCheck();
                    _presetSource = (Material)EditorGUILayout.ObjectField("기준 마테리얼", _presetSource, typeof(Material), false);
                    if (EditorGUI.EndChangeCheck() && _presetSource != null && string.IsNullOrEmpty(_newPresetName))
                        _newPresetName = _presetSource.name;
                    _newPresetName = EditorGUILayout.TextField("프리셋 이름", _newPresetName);
                    _presetCustomOnly = EditorGUILayout.ToggleLeft(
                        new GUIContent("커스텀 프로퍼티만 담기", "원본 lilToon 에는 없는 프로퍼티(= 커스텀 셰이더가 추가한 YMR+ 메뉴 항목)만 담습니다. 끄면 색·텍스처 설정을 포함한 전체 프로퍼티를 담습니다."),
                        _presetCustomOnly);
                    _presetEnableTextures = EditorGUILayout.ToggleLeft(
                        new GUIContent("텍스처 항목도 사용 상태로 저장", "마스크 같은 텍스처는 마테리얼마다 다른 경우가 많아 기본은 꺼 둡니다. 꺼 둬도 항목은 저장되며 프리셋 인스펙터에서 켤 수 있습니다."),
                        _presetEnableTextures);

                    using (new EditorGUI.DisabledScope(_presetSource == null))
                    {
                        if (GUILayout.Button("프리셋 생성", GUILayout.Height(22))) CreatePreset();
                    }
                }
            }
        }

        void CreatePreset()
        {
            if (_families == null) RefreshTargets();
            string info;
            var preset = DkeiShaderConverterCore.CapturePreset(_presetSource, _presetCustomOnly, _presetEnableTextures, _families, out info);
            if (preset.entries.Count == 0)
            {
                DestroyImmediate(preset);
                EditorUtility.DisplayDialog("프리셋", "담을 프로퍼티가 없습니다.\n" + info, "확인");
                return;
            }
            var name = string.IsNullOrEmpty(_newPresetName) ? _presetSource.name : _newPresetName;
            var path = DkeiShaderConverterCore.SavePresetAsset(preset, name);
            _preset = preset;
            EditorPrefs.SetString(PrefPreset, AssetDatabase.AssetPathToGUID(path));
            _dirty = true;
            EditorGUIUtility.PingObject(preset);
            _lastResult = string.Format("프리셋 생성: {0} (항목 {1}개, 사용 {2}개). {3}", path, preset.entries.Count, preset.EnabledCount, info);
            Debug.Log("[Dkei 셰이더 변환] " + _lastResult, preset);
        }

        static string StatusText(PlanItem item)
        {
            switch (item.status)
            {
                case ItemStatus.Convertible: return "변환 가능";
                case ItemStatus.AlreadyTarget: return "이미 대상 셰이더";
                case ItemStatus.Filtered: return "다른 lilToon 계열";
                case ItemStatus.Special: return "특수 셰이더";
                case ItemStatus.NoTargetVariant: return "대상 모드 없음";
                case ItemStatus.Variant: return "Variant";
                case ItemStatus.ReadOnly: return "수정 불가";
                default: return "지원 안 함";
            }
        }

        void DrawPlan()
        {
            int convertible = _plan.Count(p => p.status == ItemStatus.Convertible);
            int already = _plan.Count(p => p.status == ItemStatus.AlreadyTarget);
            int other = _plan.Count - convertible - already;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("4. 마테리얼 확인", EditorStyles.boldLabel, GUILayout.Width(120));
                GUILayout.Label(string.Format("전체 {0}개  ·  변환 가능 {1}  ·  이미 대상 {2}  ·  제외 {3}", _plan.Count, convertible, already, other), EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                _showOnlyActionable = GUILayout.Toggle(_showOnlyActionable, "변환 가능한 것만 보기", GUILayout.Width(150));
                if (GUILayout.Button("전체 선택", GUILayout.Width(70))) SetAll(true);
                if (GUILayout.Button("전체 해제", GUILayout.Width(70))) SetAll(false);
            }

            // 셰이더 이름 두 칸은 남는 폭을 반씩 나눠 쓴다 (행마다 폭이 달라지지 않게 고정)
            float shaderCol = Mathf.Max(120f, (position.width - 24f - 200f - 110f - 40f) * 0.5f);

            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                GUILayout.Space(24);
                GUILayout.Label("마테리얼", EditorStyles.miniLabel, GUILayout.Width(200));
                GUILayout.Label("현재 셰이더", EditorStyles.miniLabel, GUILayout.Width(shaderCol));
                GUILayout.Label("→ 변환 후", EditorStyles.miniLabel, GUILayout.Width(shaderCol));
                GUILayout.Label("상태", EditorStyles.miniLabel, GUILayout.Width(110));
            }

            _planScroll = EditorGUILayout.BeginScrollView(_planScroll, GUILayout.ExpandHeight(true));
            if (_plan.Count == 0)
            {
                EditorGUILayout.HelpBox("대상 오브젝트를 추가하면 거기서 찾은 마테리얼이 여기에 나열됩니다.", MessageType.Info);
            }
            foreach (var item in _plan)
            {
                bool selectable = IsSelectable(item);
                if (_showOnlyActionable && !selectable) continue;

                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(!selectable))
                    {
                        bool sel = EditorGUILayout.Toggle(item.selected && selectable, GUILayout.Width(18));
                        if (selectable && sel != item.selected)
                        {
                            item.selected = sel;
                            if (sel) _userDeselected.Remove(item.material);
                            else _userDeselected.Add(item.material);
                        }
                    }

                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.ObjectField(item.material, typeof(Material), false, GUILayout.Width(200));

                    string cur = item.current != null ? item.current.name : "(없음)";
                    GUILayout.Label(new GUIContent(cur, cur + "\n사용처: " + item.usedBy), _clipLabel, GUILayout.Width(shaderCol));

                    string next;
                    if (item.status == ItemStatus.Convertible) next = "→ " + item.target.name;
                    else if (item.status == ItemStatus.AlreadyTarget) next = selectable ? "(프리셋만 적용)" : "—";
                    else next = "—";
                    GUILayout.Label(new GUIContent(next, string.IsNullOrEmpty(item.note) ? next : item.note), _clipLabel, GUILayout.Width(shaderCol));

                    var old = GUI.contentColor;
                    if (item.status == ItemStatus.Convertible) GUI.contentColor = new Color(0.45f, 0.85f, 0.45f);
                    else if (item.status != ItemStatus.AlreadyTarget) GUI.contentColor = new Color(0.95f, 0.75f, 0.35f);
                    GUILayout.Label(new GUIContent(StatusText(item), item.note), EditorStyles.miniLabel, GUILayout.Width(110));
                    GUI.contentColor = old;
                }
            }
            EditorGUILayout.EndScrollView();
        }

        void SetAll(bool value)
        {
            foreach (var item in _plan)
            {
                if (!IsSelectable(item)) continue;
                item.selected = value;
                if (value) _userDeselected.Remove(item.material);
                else _userDeselected.Add(item.material);
            }
        }

        void DrawRun()
        {
            var toConvert = _plan.Where(p => p.selected && p.status == ItemStatus.Convertible).ToList();
            var presetOnly = PresetActive && _presetOnAlreadyTarget
                ? _plan.Where(p => p.selected && p.status == ItemStatus.AlreadyTarget).ToList()
                : new List<PlanItem>();

            EditorGUILayout.Space(4);
            if (!string.IsNullOrEmpty(_lastResult)) EditorGUILayout.HelpBox(_lastResult, MessageType.None);

            string label;
            if (toConvert.Count > 0 && presetOnly.Count > 0) label = string.Format("셰이더 변환 {0}개 + 프리셋만 적용 {1}개 실행", toConvert.Count, presetOnly.Count);
            else if (toConvert.Count > 0) label = string.Format("선택한 {0}개 마테리얼 셰이더 변환{1}", toConvert.Count, PresetActive ? " + 프리셋 적용" : "");
            else if (presetOnly.Count > 0) label = string.Format("선택한 {0}개 마테리얼에 프리셋 적용", presetOnly.Count);
            else label = "변환할 마테리얼이 없습니다";

            using (new EditorGUI.DisabledScope(toConvert.Count + presetOnly.Count == 0))
            {
                if (GUILayout.Button(label, GUILayout.Height(34))) Run(toConvert, presetOnly);
            }
            EditorGUILayout.Space(4);
        }

        void Run(List<PlanItem> toConvert, List<PlanItem> presetOnly)
        {
            var target = CurrentTarget;
            if (target == null) return;

            string msg = "";
            if (toConvert.Count > 0)
                msg += string.Format("마테리얼 {0}개의 셰이더를 '{1}' 계열로 바꿉니다.\n렌더링 모드는 변환 전 셰이더를 그대로 따라갑니다.\n", toConvert.Count, target.Label);
            if (PresetActive)
                msg += string.Format("\n프리셋 '{0}' 의 사용 항목 {1}개를 {2}개 마테리얼에 적용합니다.\n", _preset.name, _preset.EnabledCount, toConvert.Count + presetOnly.Count);
            msg += _backup ? "\n변환 전 .mat 원본을 백업합니다." : "\n백업은 만들지 않습니다.";
            msg += "\n실행 직후에는 Ctrl+Z 로 되돌릴 수 있습니다.";

            if (!EditorUtility.DisplayDialog("셰이더 일괄 변환", msg, "실행", "취소")) return;

            Undo.IncrementCurrentGroup();
            Undo.SetCurrentGroupName(DkeiShaderConverterCore.UndoName);
            int group = Undo.GetCurrentGroup();

            string backupPath = null;
            int backupCount = 0;
            if (_backup)
            {
                try
                {
                    backupPath = DkeiShaderConverterCore.BackupMaterials(toConvert.Concat(presetOnly).Select(p => p.material), out backupCount);
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    if (!EditorUtility.DisplayDialog("셰이더 일괄 변환", "백업 중 오류가 났습니다:\n" + e.Message + "\n\n백업 없이 계속할까요?", "계속", "중단")) return;
                }
            }

            int converted = 0, presetApplied = 0, failed = 0;
            var lines = new List<string>();
            try
            {
                int total = toConvert.Count + presetOnly.Count, done = 0;
                foreach (var item in toConvert)
                {
                    EditorUtility.DisplayProgressBar("셰이더 일괄 변환", item.material.name, total > 0 ? (float)done++ / total : 1f);
                    try
                    {
                        string before = item.current.name;
                        DkeiShaderConverterCore.Convert(item, target.profile);
                        converted++;
                        int n = 0;
                        if (PresetActive) { n = DkeiShaderConverterCore.ApplyPreset(_preset, item.material); presetApplied++; }
                        lines.Add(string.Format("{0}: {1} → {2}{3}", item.material.name, before, item.material.shader.name, PresetActive ? "  (프리셋 " + n + "항목)" : ""));
                    }
                    catch (Exception e)
                    {
                        failed++;
                        Debug.LogException(e, item.material);
                    }
                }
                foreach (var item in presetOnly)
                {
                    EditorUtility.DisplayProgressBar("셰이더 일괄 변환", item.material.name, total > 0 ? (float)done++ / total : 1f);
                    try
                    {
                        int n = DkeiShaderConverterCore.ApplyPreset(_preset, item.material);
                        presetApplied++;
                        lines.Add(string.Format("{0}: 프리셋만 적용 ({1}항목)", item.material.name, n));
                    }
                    catch (Exception e)
                    {
                        failed++;
                        Debug.LogException(e, item.material);
                    }
                }
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Undo.CollapseUndoOperations(group);
            AssetDatabase.SaveAssets();

            _lastResult = string.Format("셰이더 변환 {0}개, 프리셋 적용 {1}개, 실패 {2}개.{3}",
                converted, presetApplied, failed,
                backupPath != null ? string.Format("  백업 {0}개: {1}", backupCount, backupPath) : "");
            Debug.Log("[Dkei 셰이더 변환] " + _lastResult + "\n" + string.Join("\n", lines));

            _userDeselected.Clear();
            _dirty = true;
            Repaint();
        }
    }
}
