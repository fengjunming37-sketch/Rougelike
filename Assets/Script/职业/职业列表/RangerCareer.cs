using UnityEngine;

/// <summary>游侠（远程射击：弓）。职业专属逻辑写在这里。</summary>
public class RangerCareer : CareerBase
{
    protected override void OnEnterCareer()
    {
        // TODO: 切到游侠时的专属逻辑（属性加成、被动、技能开关等）
    }

    protected override void OnExitCareer()
    {
        // TODO: 离开游侠时撤销上面的效果
    }

    protected override void Reset()
    {
        careerType = CareerType.Ranger;
        base.Reset();
    }
}
