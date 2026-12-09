using UnityEngine;

/// <summary>武士（近战爆发：武士刀，拔刀斩 / 居合）。职业专属逻辑写在这里。</summary>
public class SamuraiCareer : CareerBase
{
    protected override void OnEnterCareer()
    {
        // TODO: 切到武士时的专属逻辑（属性加成、被动、技能开关等）
    }

    protected override void OnExitCareer()
    {
        // TODO: 离开武士时撤销上面的效果
    }

    protected override void Reset()
    {
        careerType = CareerType.Samurai;
        base.Reset();
    }
}
