using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using System.Reflection;
using System.Collections.Generic;

/// <summary>
/// 현재 열린 씬에서 의상 오브젝트를 선택, 탭 이름 입력 후
/// SmartCostume > ClothDetail > [탭] > [파츠] 구조 생성 + Full/Default 프리셋 append.
/// 파츠가 8개 초과 시 A, B, C... 서브탭으로 자동 분리.
/// Usage: 히어라키에서 오브젝트 선택 → Tools/Dkei Custom Script/SmartCostume Detail only Input
/// </summary>
public class SmartCostumeDetailOnlyInput
{
    [MenuItem("Tools/Dkei Custom Script/SmartCostume Detail only Input")]
    static void Run()
    {
        var selected = Selection.activeGameObject;
        if (selected == null)
        {
            EditorUtility.DisplayDialog("SmartCostume Detail only Input",
                "히어라키에서 아바타를 먼저 선택한 뒤 실행해주세요.", "확인");
            return;
        }

        SmartCostumeDetailOnlyWindow.Open(selected);
    }
}

public class SmartCostumeDetailOnlyWindow : EditorWindow
{
    GameObject _rootObject;
    List<GameObject> _costumeOptions;
    int _selectedIdx = 0;
    string _tabName = "";
    List<(string entryName, GameObject meshObj)> _entries;
    Vector2 _scroll;

    public static void Open(GameObject rootObject)
    {
        var win = GetWindow<SmartCostumeDetailOnlyWindow>("SmartCostume Detail only Input");
        win._rootObject = rootObject;
        win._costumeOptions = GetChildrenWithSMR(rootObject);
        win._selectedIdx = 0;
        win.RefreshEntries();
        win.minSize = new Vector2(440, 380);
        win.ShowUtility();
    }

    void RefreshEntries()
    {
        if (_costumeOptions == null || _costumeOptions.Count == 0) { _entries = null; return; }
        var costume = _costumeOptions[_selectedIdx];
        _tabName = costume.name;
        _entries = CollectAllSMRs(costume);
    }

    void OnGUI()
    {
        if (_rootObject == null)
        {
            EditorGUILayout.HelpBox("오브젝트가 사라졌습니다. 창을 닫고 다시 실행해주세요.", MessageType.Error);
            return;
        }

        EditorGUILayout.LabelField("선택된 아바타", _rootObject.name, EditorStyles.boldLabel);
        EditorGUILayout.Space();

        if (_costumeOptions == null || _costumeOptions.Count == 0)
        {
            EditorGUILayout.HelpBox("선택한 오브젝트 아래에 SkinnedMeshRenderer가 있는 자식이 없습니다.", MessageType.Error);
            return;
        }

        // 의상 오브젝트 선택 드롭다운
        var optionNames = new string[_costumeOptions.Count];
        for (int i = 0; i < _costumeOptions.Count; i++)
            optionNames[i] = _costumeOptions[i].name;

        EditorGUI.BeginChangeCheck();
        _selectedIdx = EditorGUILayout.Popup("의상 오브젝트", _selectedIdx, optionNames);
        if (EditorGUI.EndChangeCheck())
            RefreshEntries();

        // 탭 이름 입력
        EditorGUILayout.Space();
        _tabName = EditorGUILayout.TextField("ClothDetail 탭 이름", _tabName);

        EditorGUILayout.Space();

        // 파츠 미리보기
        if (_entries != null && _entries.Count > 0)
        {
            bool willSplit = _entries.Count > 8;
            string splitNote = willSplit
                ? $"  (8개 초과 → A/B/C 서브탭으로 분리)"
                : "";
            EditorGUILayout.LabelField($"감지된 파츠: {_entries.Count}개{splitNote}", EditorStyles.miniLabel);
            EditorGUILayout.Space();

            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.Height(150));
            if (willSplit)
            {
                int groupIdx = 0;
                for (int i = 0; i < _entries.Count; i += 8)
                {
                    string sub = ((char)('A' + groupIdx)).ToString();
                    int count = System.Math.Min(8, _entries.Count - i);
                    EditorGUILayout.LabelField($"▶ {sub} ({count}개)", EditorStyles.boldLabel);
                    for (int j = 0; j < count; j++)
                        EditorGUILayout.LabelField($"      • {_entries[i + j].entryName}", EditorStyles.miniLabel);
                    groupIdx++;
                }
            }
            else
            {
                foreach (var (entryName, _) in _entries)
                    EditorGUILayout.LabelField($"  • {entryName}", EditorStyles.miniLabel);
            }
            EditorGUILayout.EndScrollView();
        }
        else
        {
            EditorGUILayout.HelpBox("선택한 의상 오브젝트 아래에 파츠가 없습니다.", MessageType.Warning);
        }

        EditorGUILayout.Space();
        string tabLabel = string.IsNullOrEmpty(_tabName) ? "?" : _tabName;
        EditorGUILayout.HelpBox(
            $"ClothDetail > [{tabLabel}] 구조 생성 후\n기존 Full 컨테이너 유지 + 새 파츠 append → Default 복사.",
            MessageType.Info);
        EditorGUILayout.Space();

        bool canRun = _entries != null && _entries.Count > 0 && !string.IsNullOrEmpty(_tabName);
        EditorGUI.BeginDisabledGroup(!canRun);
        if (GUILayout.Button("ClothDetail + 프리셋 실행", GUILayout.Height(32)))
        {
            var tabName = _tabName;
            var entries = _entries;
            Close();
            RunSetup(tabName, entries);
        }
        EditorGUI.EndDisabledGroup();
    }

    // ── 의상 아래 모든 SMR 수집 (평탄) ──────────────────────────────────
    static List<(string, GameObject)> CollectAllSMRs(GameObject costumeRoot)
    {
        var result = new List<(string, GameObject)>();
        foreach (var smr in costumeRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            result.Add((smr.gameObject.name, smr.gameObject));
        return result;
    }

    // ── 직접 자식 중 SMR이 있는 것만 수집 ────────────────────────────────
    static List<GameObject> GetChildrenWithSMR(GameObject root)
    {
        var result = new List<GameObject>();
        foreach (Transform child in root.transform)
            if (child.GetComponentsInChildren<SkinnedMeshRenderer>(true).Length > 0)
                result.Add(child.gameObject);
        return result;
    }

    // ── 메인 실행 ─────────────────────────────────────────────────────────
    static void RunSetup(string tabName, List<(string entryName, GameObject meshObj)> entries)
    {
        Debug.Log($"[DetailOnly] 시작. 탭: {tabName}, 파츠: {entries.Count}개");

        var scGO = GameObject.Find("SmartCostume");
        if (scGO == null) { Debug.LogError("[DetailOnly] SmartCostume을 찾을 수 없습니다."); return; }

        var clothDetailT = scGO.transform.Find("ClothDetail");
        if (clothDetailT == null) { Debug.LogError("[DetailOnly] ClothDetail을 찾을 수 없습니다."); return; }

        Component templateCostumeComp = FindFirstComponent(clothDetailT, "SmartCostume_Costume");
        Component templateGroupComp   = FindFirstComponent(clothDetailT, "SmartCostume_CostumeGroup");
        Component templateTabComp     = FindFirstComponent(clothDetailT, "SmartCostume_CostumeTab");

        if (templateCostumeComp == null || templateGroupComp == null || templateTabComp == null)
        {
            Debug.LogError("[DetailOnly] ClothDetail에서 템플릿 컴포넌트를 찾을 수 없습니다.");
            return;
        }

        // ClothDetail 바로 아래에 메인 탭 생성
        var tabGO = GetOrCreateTab(clothDetailT.gameObject, tabName, templateTabComp);

        // 엔트리 추가 (8개 초과 시 A/B/C 서브탭 분리)
        var newGroups = new List<Component>();
        AddEntries(tabGO, entries, templateTabComp, templateGroupComp, templateCostumeComp, newGroups);

        Debug.Log($"[DetailOnly] ClothDetail > [{tabName}] 에 {entries.Count}개 파츠 추가 완료.");

        // 프리셋: 기존 Full 유지 + 새 파츠 append + Default 복사
        AppendToPreset(clothDetailT, newGroups);

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(SceneManager.GetActiveScene());
        Debug.Log("[DetailOnly] === SmartCostume Detail only Input 완료! ===");
    }

    // ── 엔트리 추가 (8개 초과 시 A/B/C 서브탭 분리) ──────────────────────
    static void AddEntries(
        GameObject tabGO,
        List<(string entryName, GameObject meshObj)> entries,
        Component templateTabComp,
        Component templateGroupComp,
        Component templateCostumeComp,
        List<Component> outNewGroups)
    {
        if (entries.Count <= 8)
        {
            foreach (var (entryName, meshObj) in entries)
            {
                var go = CreateEntry(tabGO, entryName, meshObj, templateGroupComp, templateCostumeComp);
                var grp = go.GetComponent(templateGroupComp.GetType());
                if (grp != null) outNewGroups.Add(grp);
            }
        }
        else
        {
            int groupIdx = 0;
            for (int i = 0; i < entries.Count; i += 8)
            {
                string subTabName = ((char)('A' + groupIdx)).ToString();
                var subTabGO = GetOrCreateTab(tabGO, subTabName, templateTabComp);
                int count = System.Math.Min(8, entries.Count - i);
                for (int j = 0; j < count; j++)
                {
                    var (entryName, meshObj) = entries[i + j];
                    var go = CreateEntry(subTabGO, entryName, meshObj, templateGroupComp, templateCostumeComp);
                    var grp = go.GetComponent(templateGroupComp.GetType());
                    if (grp != null) outNewGroups.Add(grp);
                }
                groupIdx++;
                Debug.Log($"[DetailOnly]   서브탭 [{subTabName}]: {count}개");
            }
        }
    }

    // ── 프리셋: 기존 Full 컨테이너 유지 + 새 그룹 append + Default 복사 ──
    static void AppendToPreset(Transform clothDetailT, List<Component> newGroups)
    {
        var scGO    = clothDetailT.parent.gameObject;
        var presetT = scGO.transform.Find("PRESET");
        if (presetT == null) { Debug.LogError("[DetailOnly] PRESET을 찾을 수 없습니다."); return; }

        var fullT = presetT.Find("Full");
        if (fullT == null) { Debug.LogError("[DetailOnly] Full 프리셋을 찾을 수 없습니다."); return; }

        var fullLink = fullT.GetComponent("SmartCostume_CostumeLink");
        if (fullLink == null) { Debug.LogError("[DetailOnly] SmartCostume_CostumeLink를 찾을 수 없습니다."); return; }

        var linkType       = fullLink.GetType();
        var containerField = linkType.GetField("container",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (containerField == null) { Debug.LogError("[DetailOnly] container 필드를 찾을 수 없습니다."); return; }

        var existing  = containerField.GetValue(fullLink) as System.Array;
        var elemType  = containerField.FieldType.GetElementType();
        var groupField = elemType.GetField("group",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        var showField  = elemType.GetField("show",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        int existingCount = existing != null ? existing.Length : 0;
        var arr = System.Array.CreateInstance(elemType, existingCount + newGroups.Count);

        // 기존 항목 그대로 복사 (체크 상태 포함)
        for (int i = 0; i < existingCount; i++)
            arr.SetValue(existing.GetValue(i), i);

        // 새 파츠 맨 아래에 append (모두 체크)
        for (int i = 0; i < newGroups.Count; i++)
        {
            var elem = System.Activator.CreateInstance(elemType);
            groupField?.SetValue(elem, newGroups[i]);
            showField?.SetValue(elem, true);
            arr.SetValue(elem, existingCount + i);
        }

        containerField.SetValue(fullLink, arr);
        EditorUtility.SetDirty(fullLink);

        // Default = Full 복사 (기존 Default 교체)
        var oldDefault = presetT.Find("Default");
        if (oldDefault != null) Object.DestroyImmediate(oldDefault.gameObject);
        var defaultGO = Object.Instantiate(fullT.gameObject, presetT);
        defaultGO.name = "Default";

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Debug.Log($"[DetailOnly] 프리셋 완료. Full: 기존 {existingCount}개 유지 + {newGroups.Count}개 신규 append. Default 갱신.");
    }

    // ── 헬퍼 ──────────────────────────────────────────────────────────────

    static Component FindFirstComponent(Transform root, string typeName)
    {
        foreach (var comp in root.GetComponentsInChildren<Component>(true))
            if (comp != null && comp.GetType().Name == typeName) return comp;
        return null;
    }

    static GameObject GetOrCreateTab(GameObject parent, string name, Component templateTabComp)
    {
        var existing = parent.transform.Find(name);
        if (existing != null) return existing.gameObject;
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform, false);
        go.AddComponent(templateTabComp.GetType());
        return go;
    }

    static GameObject CreateEntry(GameObject parent, string entryName, GameObject meshObj,
        Component templateGroupComp, Component templateCostumeComp)
    {
        var existing = parent.transform.Find(entryName);
        if (existing != null) Object.DestroyImmediate(existing.gameObject);

        var go = new GameObject(entryName);
        go.transform.SetParent(parent.transform, false);
        go.AddComponent(templateGroupComp.GetType());

        var costume        = go.AddComponent(templateCostumeComp.GetType());
        var containerField = costume.GetType().GetField("container",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

        if (containerField != null)
        {
            var elemType = containerField.FieldType.GetElementType();
            var arr      = System.Array.CreateInstance(elemType, 1);
            var elem     = System.Activator.CreateInstance(elemType);
            elemType.GetField("obj",  BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(elem, meshObj);
            elemType.GetField("show", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.SetValue(elem, true);
            arr.SetValue(elem, 0);
            containerField.SetValue(costume, arr);
        }

        EditorUtility.SetDirty(costume);
        return go;
    }
}
