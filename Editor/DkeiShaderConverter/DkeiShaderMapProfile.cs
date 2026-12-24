using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dkei.ShaderConverter
{
    /// <summary>
    /// lilToon 계열이 아닌 셰이더끼리의 변환 규칙(확장용).
    /// "이 셰이더는 저 셰이더로" 쌍을 직접 적어 두면 셰이더 일괄 변환 창의 '변환 대상'에 나타난다.
    /// 프로퍼티 이름이 서로 다르면 propertyRenames 에 적어 값을 옮길 수 있다.
    /// </summary>
    [CreateAssetMenu(menuName = "Dkei/Shader Map Profile (셰이더 변환 규칙)", fileName = "ShaderMapProfile")]
    public class DkeiShaderMapProfile : ScriptableObject
    {
        [Serializable]
        public class ShaderPair
        {
            public Shader from;
            public Shader to;
        }

        [Serializable]
        public class PropertyRename
        {
            public string from;
            public string to;
        }

        [TextArea(2, 6)] public string description;
        public List<ShaderPair> pairs = new List<ShaderPair>();
        public List<PropertyRename> propertyRenames = new List<PropertyRename>();
    }
}
