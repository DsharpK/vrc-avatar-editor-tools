using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dkei.ShaderConverter
{
    /// <summary>
    /// 마테리얼 프로퍼티 값 묶음(프리셋).
    /// 셰이더 일괄 변환 창에서 변환과 동시에 적용하거나, 이미 변환된 마테리얼에 따로 적용할 수 있다.
    /// 항목별 enabled 를 끄면 그 프로퍼티는 적용하지 않는다.
    /// </summary>
    public class DkeiMaterialPreset : ScriptableObject
    {
        public enum PropKind { Float, Int, Color, Vector, Texture }

        [Serializable]
        public class Entry
        {
            public bool enabled = true;
            public string name;
            public string label;
            public PropKind kind;
            public float floatValue;
            public int intValue;
            public Color colorValue = Color.white;
            public Vector4 vectorValue;
            public Texture textureValue;
            public Vector2 textureScale = Vector2.one;
            public Vector2 textureOffset = Vector2.zero;
        }

        [TextArea(2, 6)] public string description;
        public string sourceMaterialPath;
        public string sourceShaderName;
        public List<Entry> entries = new List<Entry>();

        public int EnabledCount
        {
            get
            {
                int n = 0;
                foreach (var e in entries) if (e != null && e.enabled) n++;
                return n;
            }
        }
    }
}
