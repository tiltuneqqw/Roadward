using LetTheDeadManTalk.Core;

namespace LetTheDeadManTalk.Entities.Skills;

public interface ISkillExecution
{
    bool AllowsPlayerMovement => false;
    bool Tick(float dt, Player player, PlayerBalanceConfig balanceConfig, SkillController controller);
    void Cancel(Player player);
}
