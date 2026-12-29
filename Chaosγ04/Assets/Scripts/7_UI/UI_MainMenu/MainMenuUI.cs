using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;

public class MainMenuUI : MonoBehaviour
{
    [Header("UI引用")]
    public TextMeshProUGUI startGameButtonText;

    private void Start()
    {
        // 检查是否有中途战斗存档
        if (CombatStatsManager.Instance != null && CombatStatsManager.Instance.hasSavedGame)
        {
            if (startGameButtonText != null) startGameButtonText.text = "继续游戏\r\n<size=13><cspace=0.2em><color=#6DFFF2>JOURNEY</color></cspace></size>";
        }
        else
        {
            if (startGameButtonText != null) startGameButtonText.text = "开始游戏\r\n<size=13><cspace=0.2em><color=#6DFFF2>JOURNEY</color></cspace></size>";
        }
    }

    public void OnStartGameClicked()
    {
        // 如果有中途存档，直接读战斗快照
        if (CombatStatsManager.Instance != null && CombatStatsManager.Instance.hasSavedGame)
        {
            Debug.Log($"读取战斗存档，正在返回场景: {CombatStatsManager.Instance.savedSceneName}");
            SceneManager.LoadScene(CombatStatsManager.Instance.savedSceneName);
        }
        else
        {
            Debug.Log("开启新游戏，初始化本局数据...");

            var run = RunDataManager.Instance;
            if (run == null)
            {
                Debug.LogError("主菜单缺少 RunDataManager");
                return;
            }
            run.ResetRunData();
            CombatStatsManager.Instance?.InitializeCombatStats();
            run.currentNodeType = MapNodeType.MinorEnemy;
            SceneManager.LoadScene(MapGenerator.TutorialScene);
        }
    }
}