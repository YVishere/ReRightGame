using UnityEngine;

public enum GameState{freeRoam, dialogMode};
public class GameController : MonoBehaviour{
    [SerializeField] PlayerController playerController;
    //[SerializeField] somethingelse somethingelse;
    [SerializeField] Camera worldCamera;
    GameState state;

    private void Start(){

        DialogManager.Instance.OnShowDialog += () => {
            state = GameState.dialogMode;
        };

        DialogManager.Instance.OnCloseDialog += () => {
            if (state == GameState.dialogMode){
                state = GameState.freeRoam;
            }
        };

        if (!constData._tcp){
#pragma warning disable CS0162
            GameClock.Instance.OnGameMinutePassed += decayNPCMemories;
#pragma warning restore CS0162
        }
    }

    private void OnDestroy(){
        if (!constData._tcp){
#pragma warning disable CS0162
            GameClock.Instance.OnGameMinutePassed -= decayNPCMemories;
#pragma warning restore CS0162
        }
    }

    private void decayNPCMemories(GameTimestamp now){
        UnityLLM.Instance.ApplyMemoryDecay(now);
    }
    private void Update(){
        if (state == GameState.freeRoam){
            playerController.HandleUpdate();
        }
        else if (state == GameState.dialogMode){
            DialogManager.Instance.HandleUpdate();
        }
    }
}
