using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Dkei.ShaderConverter
{
    /// <summary>
    /// lilToon 계열 하나(원본 lilToon 또는 커스텀 셰이더 폴더 하나).
    /// 계열마다 렌더링 모드별 셰이더 파일 이름이 같다(lts = 불투명, lts_cutout = 컷아웃,
    /// lts_trans = 반투명, lts_twotrans = 투패스 반투명, _o = 아웃라인 ...).
    /// 그래서 "같은 파일 이름끼리" 바꾸면 렌더링 모드가 그대로 유지된다.
    /// </summary>
    public sealed class LilFamily
    {
        public string displayName;
        public string shaderName;
        public string folder;
        public bool isOriginal;

        public Shader GetShader(string key)
        {
            var first = isOriginal ? ".shader" : ".lilcontainer";
            var second = isOriginal ? ".lilcontainer" : ".shader";
            var s = AssetDatabase.LoadAssetAtPath<Shader>(folder + "/" + key + first);
            if (s == null) s = AssetDatabase.LoadAssetAtPath<Shader>(folder + "/" + key + second);
            return s;
        }
    }

    public sealed class ConvertTarget
    {
        public LilFamily family;
        public DkeiShaderMapProfile profile;

        public string Id
        {
            get
            {
                if (family != null) return "family:" + family.shaderName;
                return "profile:" + AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(profile));
            }
        }

        public string Label
        {
            get { return family != null ? family.displayName : "규칙 프로필: " + profile.name; }
        }
    }

    public sealed class ConvertOptions
    {
        public bool onlyFromOriginal = true;
        public bool includeSpecial = false;
    }

    public enum ItemStatus
    {
        Convertible,
        AlreadyTarget,
        Filtered,
        Special,
        NoTargetVariant,
        Unsupported,
        Variant,
        ReadOnly
    }

    public sealed class PlanItem
    {
        public Material material;
        public Shader current;
        public Shader target;
        public ItemStatus status;
        public string note;
        public string usedBy;
        public bool selected;
    }

    public static class DkeiShaderConverterCore
    {
        public const string UndoName = "Dkei 셰이더 일괄 변환";
        public const string PresetFolder = "Assets/DkeiShaderPresets";
        public const string BackupFolderName = "_DkeiShaderConvertBackup";

        // ───────────────────────── lilToon 계열 탐색 ─────────────────────────

        static string Dir(string assetPath)
        {
            var d = Path.GetDirectoryName(assetPath);
            return string.IsNullOrEmpty(d) ? "" : d.Replace('\\', '/');
        }

        public static List<LilFamily> FindFamilies()
        {
            var list = new List<LilFamily>();

            var orig = Shader.Find("lilToon");
            if (orig != null)
            {
                var p = AssetDatabase.GetAssetPath(orig);
                if (!string.IsNullOrEmpty(p))
                    list.Add(new LilFamily { displayName = "lilToon (원본)", shaderName = "lilToon", folder = Dir(p), isOriginal = true });
            }

            var customDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:Shader"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                if (p.EndsWith(".lilcontainer", StringComparison.OrdinalIgnoreCase)) customDirs.Add(Dir(p));
            }

            var custom = new List<LilFamily>();
            foreach (var dir in customDirs)
            {
                var datas = dir + "/lilCustomShaderDatas.lilblock";
                if (!File.Exists(datas)) continue;
                string text;
                try { text = File.ReadAllText(datas); }
                catch (Exception) { continue; }
                var m = Regex.Match(text, "ShaderName\\s+\"([^\"]*)\"");
                if (!m.Success) continue;
                custom.Add(new LilFamily { displayName = m.Groups[1].Value, shaderName = m.Groups[1].Value, folder = dir, isOriginal = false });
            }

            // 같은 이름을 선언한 폴더가 둘 이상이면 폴더로 구분
            foreach (var g in custom.GroupBy(f => f.shaderName).Where(g => g.Count() > 1))
                foreach (var f in g) f.displayName = f.shaderName + "  [" + f.folder + "]";

            list.AddRange(custom.OrderBy(f => f.displayName, StringComparer.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>셰이더가 어느 계열의 어떤 모드(파일 이름)인지 알아낸다.</summary>
        public static bool TryGetVariant(Shader shader, List<LilFamily> families, out LilFamily family, out string key)
        {
            family = null;
            key = null;
            if (shader == null || families == null) return false;
            var p = AssetDatabase.GetAssetPath(shader);
            if (string.IsNullOrEmpty(p)) return false;
            var dir = Dir(p);
            foreach (var f in families)
            {
                if (string.Equals(f.folder, dir, StringComparison.OrdinalIgnoreCase)) { family = f; break; }
            }
            if (family == null) return false;
            key = Path.GetFileNameWithoutExtension(p);
            // ltspass_* 는 다른 셰이더가 UsePass 로 불러 쓰는 내부용이라 마테리얼 변환 대상이 아니다
            if (key.StartsWith("ltspass", StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>lilToon 의 "_lil/" 특수 셰이더(FakeShadow, Overlay, OutlineOnly, FurOnly)와 Multi 계열.</summary>
        public static bool IsSpecialKey(string key, List<LilFamily> families)
        {
            if (string.IsNullOrEmpty(key)) return false;
            if (key.StartsWith("ltsmulti", StringComparison.OrdinalIgnoreCase)) return true;
            var orig = families.FirstOrDefault(f => f.isOriginal);
            var s = orig != null ? orig.GetShader(key) : null;
            return s != null && s.name.StartsWith("_lil/", StringComparison.Ordinal);
        }

        // ───────────────────────── 마테리얼 수집 ─────────────────────────

        public static Dictionary<Material, string> CollectMaterials(IEnumerable<Object> sources, bool includeInactive, bool includeComponentRefs)
        {
            var result = new Dictionary<Material, string>();
            if (sources == null) return result;

            foreach (var src in sources)
            {
                if (src == null) continue;

                if (src is Material mat)
                {
                    Add(result, mat, "직접 지정");
                    continue;
                }

                if (src is GameObject go)
                {
                    foreach (var r in go.GetComponentsInChildren<Renderer>(includeInactive))
                    {
                        if (r == null) continue;
                        foreach (var m in r.sharedMaterials) Add(result, m, r.name);
                    }

                    if (includeComponentRefs)
                    {
                        foreach (var c in go.GetComponentsInChildren<Component>(includeInactive))
                        {
                            if (c == null || c is Renderer || c is Transform || c is MeshFilter || c is Animator) continue;
                            CollectFromComponent(result, c);
                        }
                    }
                    continue;
                }

                var path = AssetDatabase.GetAssetPath(src);
                if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path))
                {
                    foreach (var guid in AssetDatabase.FindAssets("t:Material", new[] { path }))
                    {
                        var mp = AssetDatabase.GUIDToAssetPath(guid);
                        if (!mp.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                        Add(result, AssetDatabase.LoadAssetAtPath<Material>(mp), "폴더: " + path);
                    }
                }
            }
            return result;
        }

        static void CollectFromComponent(Dictionary<Material, string> result, Component c)
        {
            SerializedObject so;
            try { so = new SerializedObject(c); }
            catch (Exception) { return; }

            using (so)
            {
                var it = so.GetIterator();
                bool enter = true;
                while (it.Next(enter))
                {
                    enter = true;
                    if (it.propertyType == SerializedPropertyType.String) { enter = false; continue; }
                    if (it.propertyType == SerializedPropertyType.ObjectReference)
                    {
                        var m = it.objectReferenceValue as Material;
                        if (m != null) Add(result, m, c.GetType().Name + " (" + c.name + ")");
                        continue;
                    }
                    if (it.isArray)
                    {
                        if (it.arraySize == 0) { enter = false; continue; }
                        // 숫자·벡터 배열(정점 데이터 등)은 들어가지 않는다
                        var first = it.GetArrayElementAtIndex(0);
                        var t = first.propertyType;
                        if (t != SerializedPropertyType.ObjectReference && t != SerializedPropertyType.Generic && t != SerializedPropertyType.ManagedReference)
                            enter = false;
                    }
                }
            }
        }

        static void Add(Dictionary<Material, string> result, Material m, string usedBy)
        {
            if (m == null) return;
            if (!result.ContainsKey(m)) result.Add(m, usedBy);

            // Variant 는 셰이더를 부모에게서 물려받으므로 맨 위 부모도 함께 목록에 올린다
            if (m.isVariant)
            {
                var p = m.parent;
                int guard = 0;
                while (p != null && p.isVariant && guard++ < 32) p = p.parent;
                if (p != null && !result.ContainsKey(p)) result.Add(p, "Variant 부모 (" + m.name + ")");
            }
        }

        // ───────────────────────── 변환 계획 ─────────────────────────

        public static PlanItem Evaluate(Material m, string usedBy, ConvertTarget target, ConvertOptions options, List<LilFamily> families)
        {
            var item = new PlanItem { material = m, usedBy = usedBy, current = m != null ? m.shader : null };
            if (m == null) { item.status = ItemStatus.Unsupported; item.note = "마테리얼 없음"; return item; }

            var path = AssetDatabase.GetAssetPath(m);
            if (!string.IsNullOrEmpty(path))
            {
                if (path.StartsWith("Packages/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Library/", StringComparison.OrdinalIgnoreCase) || path.StartsWith("Resources/", StringComparison.OrdinalIgnoreCase))
                { item.status = ItemStatus.ReadOnly; item.note = "패키지·내장 마테리얼이라 수정 불가"; return item; }
                if (!path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase) && !path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                { item.status = ItemStatus.ReadOnly; item.note = "모델 파일에 내장된 마테리얼이라 수정 불가"; return item; }
            }

            if (m.isVariant) { item.status = ItemStatus.Variant; item.note = "Variant: 부모 마테리얼을 변환하면 따라감"; return item; }
            if (item.current == null) { item.status = ItemStatus.Unsupported; item.note = "셰이더 없음"; return item; }
            if (target == null) { item.status = ItemStatus.Unsupported; item.note = "변환 대상이 선택되지 않음"; return item; }

            if (target.profile != null)
            {
                DkeiShaderMapProfile.ShaderPair pair = null;
                bool isTarget = false;
                foreach (var p in target.profile.pairs)
                {
                    if (p == null) continue;
                    if (p.from == item.current && pair == null) pair = p;
                    if (p.to == item.current) isTarget = true;
                }
                if (pair == null)
                {
                    if (isTarget) { item.status = ItemStatus.AlreadyTarget; item.note = "이미 대상 셰이더"; }
                    else { item.status = ItemStatus.Unsupported; item.note = "규칙 프로필에 이 셰이더의 변환 쌍이 없음"; }
                    return item;
                }
                if (pair.to == null) { item.status = ItemStatus.NoTargetVariant; item.note = "규칙 프로필의 대상 셰이더가 비어 있음"; return item; }
                item.target = pair.to;
                item.status = ItemStatus.Convertible;
                return item;
            }

            LilFamily srcFamily;
            string key;
            if (!TryGetVariant(item.current, families, out srcFamily, out key))
            { item.status = ItemStatus.Unsupported; item.note = "lilToon 계열 셰이더가 아님"; return item; }

            if (srcFamily == target.family) { item.status = ItemStatus.AlreadyTarget; item.note = "이미 대상 셰이더"; item.target = item.current; return item; }

            if (options.onlyFromOriginal && !srcFamily.isOriginal)
            { item.status = ItemStatus.Filtered; item.note = "다른 lilToon 계열 (" + srcFamily.shaderName + ") — 옵션에서 허용 가능"; return item; }

            if (!options.includeSpecial && IsSpecialKey(key, families))
            { item.status = ItemStatus.Special; item.note = "특수 셰이더 (FakeShadow·Overlay·OutlineOnly·FurOnly·Multi) — 옵션에서 허용 가능"; return item; }

            var t = target.family.GetShader(key);
            if (t == null) { item.status = ItemStatus.NoTargetVariant; item.note = "대상 계열에 같은 렌더링 모드(" + key + ") 셰이더가 없음"; return item; }

            item.target = t;
            item.status = ItemStatus.Convertible;
            return item;
        }

        // ───────────────────────── 변환 ─────────────────────────

        public static int GetCustomRenderQueue(Material m)
        {
            using (var so = new SerializedObject(m))
            {
                var p = so.FindProperty("m_CustomRenderQueue");
                return p != null ? p.intValue : -1;
            }
        }

        struct SavedValue
        {
            public string to;
            public ShaderPropertyType type;
            public float f;
            public int i;
            public Color c;
            public Vector4 v;
            public Texture t;
            public Vector2 scale;
            public Vector2 offset;
        }

        /// <summary>
        /// 셰이더만 바꾼다. 렌더 큐(직접 지정했든 "셰이더 값 사용"이든)와 프로퍼티 값은 그대로 둔다.
        /// lilToon 은 렌더링 모드를 셰이더 자체가 결정하므로, 같은 모드의 대상 셰이더로 바꾸면 모드가 유지된다.
        /// </summary>
        public static void Convert(PlanItem item, DkeiShaderMapProfile profile)
        {
            var m = item.material;
            if (m == null || item.target == null) return;

            Undo.RecordObject(m, UndoName);

            var saved = new List<SavedValue>();
            if (profile != null && profile.propertyRenames != null)
            {
                var oldShader = m.shader;
                foreach (var r in profile.propertyRenames)
                {
                    if (r == null || string.IsNullOrEmpty(r.from) || string.IsNullOrEmpty(r.to) || oldShader == null) continue;
                    int idx = oldShader.FindPropertyIndex(r.from);
                    if (idx < 0) continue;
                    var sv = new SavedValue { to = r.to, type = oldShader.GetPropertyType(idx) };
                    switch (sv.type)
                    {
                        case ShaderPropertyType.Color: sv.c = m.GetColor(r.from); break;
                        case ShaderPropertyType.Vector: sv.v = m.GetVector(r.from); break;
                        case ShaderPropertyType.Int: sv.i = m.GetInteger(r.from); break;
                        case ShaderPropertyType.Texture:
                            sv.t = m.GetTexture(r.from);
                            sv.scale = m.GetTextureScale(r.from);
                            sv.offset = m.GetTextureOffset(r.from);
                            break;
                        default: sv.f = m.GetFloat(r.from); break;
                    }
                    saved.Add(sv);
                }
            }

            int customQueue = GetCustomRenderQueue(m);
            m.shader = item.target;
            m.renderQueue = customQueue; // -1 이면 "셰이더 값 사용" 상태로 유지

            foreach (var sv in saved)
            {
                int idx = item.target.FindPropertyIndex(sv.to);
                if (idx < 0) continue;
                var type = item.target.GetPropertyType(idx);
                bool sameKind = type == sv.type
                    || (IsFloatLike(type) && IsFloatLike(sv.type));
                if (!sameKind) continue;
                switch (type)
                {
                    case ShaderPropertyType.Color: m.SetColor(sv.to, sv.c); break;
                    case ShaderPropertyType.Vector: m.SetVector(sv.to, sv.v); break;
                    case ShaderPropertyType.Int: m.SetInteger(sv.to, sv.i); break;
                    case ShaderPropertyType.Texture:
                        m.SetTexture(sv.to, sv.t);
                        m.SetTextureScale(sv.to, sv.scale);
                        m.SetTextureOffset(sv.to, sv.offset);
                        break;
                    default: m.SetFloat(sv.to, sv.f); break;
                }
            }

            EditorUtility.SetDirty(m);
        }

        static bool IsFloatLike(ShaderPropertyType t)
        {
            return t == ShaderPropertyType.Float || t == ShaderPropertyType.Range;
        }

        /// <summary>변환 전 .mat 파일을 프로젝트 폴더(Assets 밖)에 복사해 둔다. 복사한 폴더 경로를 돌려준다.</summary>
        public static string BackupMaterials(IEnumerable<Material> materials, out int count)
        {
            count = 0;
            var projectRoot = Directory.GetParent(Application.dataPath).FullName;
            var root = Path.Combine(projectRoot, BackupFolderName, DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            foreach (var m in materials)
            {
                if (m == null) continue;
                var path = AssetDatabase.GetAssetPath(m);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".mat", StringComparison.OrdinalIgnoreCase)) continue;
                AssetDatabase.SaveAssetIfDirty(m);
                var src = Path.Combine(projectRoot, path);
                if (!File.Exists(src)) continue;
                var dst = Path.Combine(root, path);
                Directory.CreateDirectory(Path.GetDirectoryName(dst));
                File.Copy(src, dst, true);
                count++;
            }
            return count > 0 ? root : null;
        }

        // ───────────────────────── 프리셋 ─────────────────────────

        /// <summary>
        /// 마테리얼의 현재 값을 프리셋으로 담는다.
        /// customOnly 면 원본 lilToon 의 같은 모드 셰이더에는 없는 프로퍼티(= 커스텀 셰이더가 추가한 것)만 담는다.
        /// </summary>
        public static DkeiMaterialPreset CapturePreset(Material src, bool customOnly, bool enableTextures, List<LilFamily> families, out string info)
        {
            info = "";
            var preset = ScriptableObject.CreateInstance<DkeiMaterialPreset>();
            var shader = src.shader;
            preset.sourceMaterialPath = AssetDatabase.GetAssetPath(src);
            preset.sourceShaderName = shader != null ? shader.name : "";
            if (shader == null) { info = "마테리얼에 셰이더가 없습니다."; return preset; }

            HashSet<string> baseNames = null;
            if (customOnly)
            {
                LilFamily fam;
                string key;
                if (TryGetVariant(shader, families, out fam, out key) && !fam.isOriginal)
                {
                    var orig = families.FirstOrDefault(f => f.isOriginal);
                    var baseShader = orig != null ? orig.GetShader(key) : null;
                    if (baseShader != null)
                    {
                        baseNames = new HashSet<string>();
                        int bn = baseShader.GetPropertyCount();
                        for (int i = 0; i < bn; i++) baseNames.Add(baseShader.GetPropertyName(i));
                    }
                }
                info = baseNames != null
                    ? "커스텀 프로퍼티만 담았습니다."
                    : "커스텀 lilToon 계열 마테리얼이 아니어서 전체 프로퍼티를 담았습니다.";
            }

            int n = shader.GetPropertyCount();
            for (int i = 0; i < n; i++)
            {
                var name = shader.GetPropertyName(i);
                if (name == "_DummyProperty") continue;
                if (baseNames != null && baseNames.Contains(name)) continue;

                var e = new DkeiMaterialPreset.Entry { name = name, label = shader.GetPropertyDescription(i) };
                switch (shader.GetPropertyType(i))
                {
                    case ShaderPropertyType.Color:
                        e.kind = DkeiMaterialPreset.PropKind.Color;
                        e.colorValue = src.GetColor(name);
                        break;
                    case ShaderPropertyType.Vector:
                        e.kind = DkeiMaterialPreset.PropKind.Vector;
                        e.vectorValue = src.GetVector(name);
                        break;
                    case ShaderPropertyType.Int:
                        e.kind = DkeiMaterialPreset.PropKind.Int;
                        e.intValue = src.GetInteger(name);
                        break;
                    case ShaderPropertyType.Texture:
                        e.kind = DkeiMaterialPreset.PropKind.Texture;
                        e.textureValue = src.GetTexture(name);
                        e.textureScale = src.GetTextureScale(name);
                        e.textureOffset = src.GetTextureOffset(name);
                        e.enabled = enableTextures; // 텍스처(마스크 등)는 마테리얼마다 다르므로 기본은 꺼 둔다
                        break;
                    default:
                        e.kind = DkeiMaterialPreset.PropKind.Float;
                        e.floatValue = src.GetFloat(name);
                        break;
                }
                preset.entries.Add(e);
            }
            return preset;
        }

        public static string SavePresetAsset(DkeiMaterialPreset preset, string presetName)
        {
            if (!AssetDatabase.IsValidFolder(PresetFolder))
                AssetDatabase.CreateFolder("Assets", Path.GetFileName(PresetFolder));

            var safe = presetName ?? "";
            foreach (var ch in Path.GetInvalidFileNameChars()) safe = safe.Replace(ch, '_');
            safe = safe.Trim();
            if (string.IsNullOrEmpty(safe)) safe = "MaterialPreset";

            var path = AssetDatabase.GenerateUniqueAssetPath(PresetFolder + "/" + safe + ".asset");
            AssetDatabase.CreateAsset(preset, path);
            AssetDatabase.SaveAssets();
            return path;
        }

        /// <summary>프리셋의 사용 중인 항목을 마테리얼에 적용한다. 셰이더에 없는 프로퍼티나 종류가 다른 프로퍼티는 건너뛴다.</summary>
        public static int ApplyPreset(DkeiMaterialPreset preset, Material m)
        {
            if (preset == null || m == null || m.shader == null) return 0;
            Undo.RecordObject(m, UndoName);
            var shader = m.shader;
            int applied = 0;
            foreach (var e in preset.entries)
            {
                if (e == null || !e.enabled || string.IsNullOrEmpty(e.name)) continue;
                int idx = shader.FindPropertyIndex(e.name);
                if (idx < 0) continue;
                var type = shader.GetPropertyType(idx);
                switch (e.kind)
                {
                    case DkeiMaterialPreset.PropKind.Color:
                        if (type != ShaderPropertyType.Color) continue;
                        m.SetColor(e.name, e.colorValue);
                        break;
                    case DkeiMaterialPreset.PropKind.Vector:
                        if (type != ShaderPropertyType.Vector) continue;
                        m.SetVector(e.name, e.vectorValue);
                        break;
                    case DkeiMaterialPreset.PropKind.Int:
                        if (type == ShaderPropertyType.Int) m.SetInteger(e.name, e.intValue);
                        else if (IsFloatLike(type)) m.SetFloat(e.name, e.intValue);
                        else continue;
                        break;
                    case DkeiMaterialPreset.PropKind.Texture:
                        if (type != ShaderPropertyType.Texture) continue;
                        m.SetTexture(e.name, e.textureValue);
                        m.SetTextureScale(e.name, e.textureScale);
                        m.SetTextureOffset(e.name, e.textureOffset);
                        break;
                    default:
                        if (IsFloatLike(type)) m.SetFloat(e.name, e.floatValue);
                        else if (type == ShaderPropertyType.Int) m.SetInteger(e.name, Mathf.RoundToInt(e.floatValue));
                        else continue;
                        break;
                }
                applied++;
            }
            EditorUtility.SetDirty(m);
            return applied;
        }
    }
}
