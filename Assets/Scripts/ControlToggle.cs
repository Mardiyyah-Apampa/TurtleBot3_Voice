using UnityEngine;
using UnityEngine.InputSystem;

public class ControlToggle : MonoBehaviour
{
    public MonoBehaviour playerMoveScript;   // drag PlayerMove here
    public MonoBehaviour robotDriveScript;   // drag TurtleBotDrive here

    public bool startControllingRobot = true;

    void Start()
    {
        SetMode(startControllingRobot);
    }

    void Update()
    {
        if (Keyboard.current == null) return;

        if (Keyboard.current.tabKey.wasPressedThisFrame)
        {
            bool robotEnabled = robotDriveScript != null && robotDriveScript.enabled;
            SetMode(!robotEnabled);
        }
    }

    void SetMode(bool controlRobot)
    {
        if (playerMoveScript != null) playerMoveScript.enabled = !controlRobot;
        if (robotDriveScript != null) robotDriveScript.enabled = controlRobot;
    }
}