using System;
using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Networking;
using UnityEngine.Windows.Speech;

public class VoiceCommandManager : MonoBehaviour
{
    public TurtleBotDrive robot;

    [Header("Downstairs Waypoints")]
    public Transform kitchen;
    public Transform livingRoom;
    public Transform office;

    [Header("Downstairs Bedrooms")]
    public Transform bedroom1;
    public Transform bedroom2;

    [Header("Downstairs Bathrooms")]
    public Transform bathroom1;
    public Transform bathroom2;
    public Transform bathroom3;
    public Transform bathroom4;

    [Header("Upstairs Transition Point")]
    public Transform upstairsLanding;

    [Header("Upstairs Rooms")]
    public Transform upstairsBedroom;
    public Transform upstairsOffice;
    public Transform upstairsBathroom1;
    public Transform upstairsBathroom2;

    [Header("Voice Verification Server")]
    public string serverUrl = "http://127.0.0.1:5000";

    [Header("Voice Recording Settings")]
    public int recordSeconds = 4;
    public int sampleRate = 16000;

    private DictationRecognizer dictation;
    private NavMeshAgent agent;

    private string waitingFor = "";

    private AudioClip recordedClip;
    private string microphoneDevice;

    private bool voiceRegistered = false;
    private bool waitingForVoiceChoice = false;
    private bool initialVoiceChoiceHandled = false;
    private bool isRecordingOrVerifying = false;
    private bool isRegisteringVoice = false;

    private string pendingCommand = "";

    void Start()
    {
        if (!robot)
        {
            Debug.LogError("VoiceCommandManager: robot not set.");
            return;
        }

        agent = robot.GetComponent<NavMeshAgent>();

        if (!agent)
        {
            Debug.LogError("VoiceCommandManager: NavMeshAgent not found on robot.");
            return;
        }

        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("No microphone detected.");
            return;
        }

        microphoneDevice = Microphone.devices[0];
        Debug.Log("Using microphone: " + microphoneDevice);

        NavMeshHit hit;

        if (NavMesh.SamplePosition(robot.transform.position, out hit, 5f, NavMesh.AllAreas))
        {
            agent.Warp(hit.position);
            Debug.Log("Robot snapped to NavMesh.");
        }
        else
        {
            Debug.LogError("Could not find NavMesh near robot. Move robot closer to the blue area.");
        }

        dictation = new DictationRecognizer(ConfidenceLevel.Medium);
        dictation.DictationResult += OnDictationResult;

        dictation.DictationError += (error, hresult) =>
        {
            Debug.LogError($"Dictation error: {error} ({hresult})");
        };

        dictation.DictationComplete += (completionCause) =>
        {
            Debug.Log("Dictation completed: " + completionCause);

            if (dictation != null &&
                dictation.Status != SpeechSystemStatus.Running &&
                !isRecordingOrVerifying &&
                !isRegisteringVoice)
            {
                dictation.Start();
                Debug.Log("Dictation restarted.");
            }
        };

        dictation.Start();

        StartCoroutine(CheckVoiceStatusRoutine());

        Debug.Log("Dictation listening...");
        Debug.Log("First say: 'register my voice'. After registration, try: 'go to kitchen', 'go to upstairs bedroom', 'stop'.");
    }

    void OnDestroy()
    {
        if (dictation != null)
        {
            dictation.DictationResult -= OnDictationResult;

            if (dictation.Status == SpeechSystemStatus.Running)
            {
                dictation.Stop();
            }

            dictation.Dispose();
        }
    }

    void OnDictationResult(string text, ConfidenceLevel confidence)
    {
        if (string.IsNullOrWhiteSpace(text))
            return;

        text = text.Trim().ToLowerInvariant();
        Debug.Log($"Heard: {text}");

        if (isRegisteringVoice)
        {
            Debug.Log("Currently registering voice. Ignoring dictation result.");
            return;
        }

        if (waitingForVoiceChoice)
        {
            if (text.Contains("use existing voice"))
            {
                voiceRegistered = true;
                waitingForVoiceChoice = false;
                initialVoiceChoiceHandled = true;

                Debug.Log("Using existing registered voice.");
                Debug.Log("You can now give commands like: go to kitchen");
                return;
            }

            if (text.Contains("register my voice") || text.Contains("register voice"))
            {
                waitingForVoiceChoice = false;
                initialVoiceChoiceHandled = true;

                StartCoroutine(RegisterVoiceRoutine());
                return;
            }

            Debug.Log("Please say 'use existing voice' or 'register my voice'.");
            return;
        }

        if (isRecordingOrVerifying)
        {
            Debug.LogWarning("System is busy recording or verifying. Please wait.");
            return;
        }

        if (text.Contains("register my voice") || text.Contains("register voice"))
        {
            StartCoroutine(RegisterVoiceRoutine());
            return;
        }

        if (text.Contains("reset voice"))
        {
            StartCoroutine(ResetVoiceRoutine());
            return;
        }

        if (!voiceRegistered)
        {
            Debug.LogWarning("No voice registered yet. Say: register my voice");
            return;
        }

        pendingCommand = text;
        StartCoroutine(VerifyVoiceThenHandleCommand());
    }

    IEnumerator RegisterVoiceRoutine()
    {
        if (isRegisteringVoice)
            yield break;

        isRegisteringVoice = true;
        isRecordingOrVerifying = true;

        Debug.Log("Starting voice registration...");

        if (dictation != null && dictation.Status == SpeechSystemStatus.Running)
        {
            dictation.Stop();
            yield return new WaitForSeconds(0.5f);
        }

        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("No microphone found.");
            isRegisteringVoice = false;
            isRecordingOrVerifying = false;
            yield break;
        }

        microphoneDevice = Microphone.devices[0];

        Debug.Log("Speak clearly for " + recordSeconds + " seconds.");

        AudioClip clip = Microphone.Start(microphoneDevice, false, recordSeconds, sampleRate);

        float startWaitTime = Time.time;

        while (Microphone.GetPosition(microphoneDevice) <= 0)
        {
            if (Time.time - startWaitTime > 3f)
            {
                Debug.LogError("Microphone did not start recording.");
                Microphone.End(microphoneDevice);

                isRegisteringVoice = false;
                isRecordingOrVerifying = false;

                RestartDictationIfNeeded();
                yield break;
            }

            yield return null;
        }

        yield return new WaitForSeconds(recordSeconds);

        Microphone.End(microphoneDevice);

        Debug.Log("Finished recording voice sample.");

        byte[] wavData = WavUtility.FromAudioClip(clip);

        WWWForm form = new WWWForm();
        form.AddBinaryData("audio", wavData, "registered_voice.wav", "audio/wav");

        using (UnityWebRequest request = UnityWebRequest.Post(serverUrl + "/register", form))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                voiceRegistered = true;
                waitingForVoiceChoice = false;
                initialVoiceChoiceHandled = true;

                Debug.Log("Voice registered successfully.");
                Debug.Log("Response: " + request.downloadHandler.text);
                Debug.Log("You can now say commands like: go to kitchen");
            }
            else
            {
                voiceRegistered = false;

                Debug.LogError("Voice registration failed: " + request.error);
                Debug.LogError("Response: " + request.downloadHandler.text);
            }
        }

        isRegisteringVoice = false;
        isRecordingOrVerifying = false;

        yield return new WaitForSeconds(0.5f);

        RestartDictationIfNeeded();
    }

    IEnumerator CheckVoiceStatusRoutine()
    {
        // Do not ask again if the user has already chosen during this Play session
        if (initialVoiceChoiceHandled)
        {
            yield break;
        }

        using (UnityWebRequest request = UnityWebRequest.Get(serverUrl + "/status"))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                string response = request.downloadHandler.text;
                Debug.Log("Voice status response: " + response);

                if (response.Contains("\"registered\":true"))
                {
                    waitingForVoiceChoice = true;

                    Debug.Log("A registered voice already exists.");
                    Debug.Log("Say 'use existing voice' to continue, or say 'register my voice' to replace it.");
                }
                else
                {
                    waitingForVoiceChoice = false;
                    voiceRegistered = false;

                    Debug.Log("No registered voice found.");
                    Debug.Log("Please say: register my voice");
                }
            }
            else
            {
                Debug.LogError("Could not check voice status. Make sure the Python server is running.");
                Debug.LogError("Error: " + request.error);
            }
        }
    }

    IEnumerator VerifyVoiceThenHandleCommand()
    {
        isRecordingOrVerifying = true;

        Debug.Log("Verifying speaker before running command...");
        Debug.Log("Repeat the command clearly for " + recordSeconds + " seconds.");

        yield return StartCoroutine(RecordAudio());

        if (recordedClip == null)
        {
            Debug.LogError("No recorded audio found for verification.");
            isRecordingOrVerifying = false;
            RestartDictationIfNeeded();
            yield break;
        }

        byte[] wavData = WavUtility.FromAudioClip(recordedClip);

        WWWForm form = new WWWForm();
        form.AddBinaryData("audio", wavData, "command_voice.wav", "audio/wav");

        using (UnityWebRequest request = UnityWebRequest.Post(serverUrl + "/verify", form))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                string response = request.downloadHandler.text;
                Debug.Log("Verification response: " + response);

                if (response.Contains("\"verified\":true"))
                {
                    Debug.Log("Voice accepted.");
                    Debug.Log("Running command: " + pendingCommand);

                    HandleCommand(pendingCommand);
                }
                else
                {
                    Debug.LogWarning("Voice rejected. Command ignored.");
                }
            }
            else
            {
                Debug.LogError("Voice verification failed: " + request.error);
                Debug.LogError("Response: " + request.downloadHandler.text);
            }
        }

        isRecordingOrVerifying = false;

        RestartDictationIfNeeded();
    }

    IEnumerator ResetVoiceRoutine()
    {
        isRecordingOrVerifying = true;

        if (dictation != null && dictation.Status == SpeechSystemStatus.Running)
        {
            dictation.Stop();
            yield return new WaitForSeconds(0.3f);
        }

        using (UnityWebRequest request = UnityWebRequest.PostWwwForm(serverUrl + "/reset", ""))
        {
            yield return request.SendWebRequest();

            if (request.result == UnityWebRequest.Result.Success)
            {
                voiceRegistered = false;
                waitingForVoiceChoice = false;
                initialVoiceChoiceHandled = true;
                waitingFor = "";
                pendingCommand = "";

                Debug.Log("Registered voice reset successfully.");
                Debug.Log("Say: register my voice");
            }
            else
            {
                Debug.LogError("Reset failed: " + request.error);
                Debug.LogError("Response: " + request.downloadHandler.text);
            }
        }

        isRecordingOrVerifying = false;

        RestartDictationIfNeeded();
    }

    IEnumerator RecordAudio()
    {
        if (dictation != null && dictation.Status == SpeechSystemStatus.Running)
        {
            dictation.Stop();
            yield return new WaitForSeconds(0.3f);
        }

        if (Microphone.devices.Length == 0)
        {
            Debug.LogError("No microphone found.");
            recordedClip = null;
            yield break;
        }

        microphoneDevice = Microphone.devices[0];

        recordedClip = Microphone.Start(microphoneDevice, false, recordSeconds, sampleRate);

        float startWaitTime = Time.time;

        while (Microphone.GetPosition(microphoneDevice) <= 0)
        {
            if (Time.time - startWaitTime > 3f)
            {
                Debug.LogError("Microphone did not start recording.");
                Microphone.End(microphoneDevice);
                recordedClip = null;
                yield break;
            }

            yield return null;
        }

        yield return new WaitForSeconds(recordSeconds);

        Microphone.End(microphoneDevice);

        Debug.Log("Audio recording finished.");
    }

    void RestartDictationIfNeeded()
    {
        if (dictation != null &&
            dictation.Status != SpeechSystemStatus.Running &&
            !isRecordingOrVerifying &&
            !isRegisteringVoice)
        {
            dictation.Start();
            Debug.Log("Dictation restarted.");
        }
    }

    void HandleCommand(string cmd)
    {
        if (cmd.Contains("stop"))
        {
            waitingFor = "";
            robot.Stop();

            if (agent && agent.isOnNavMesh)
            {
                agent.ResetPath();
            }

            return;
        }

        if (waitingFor == "bedroom")
        {
            if ((cmd.Contains("one") || cmd.Contains("1") || cmd.Contains("first")) && bedroom1)
            {
                waitingFor = "";
                NavigateTo(bedroom1);
                return;
            }

            if ((cmd.Contains("two") || cmd.Contains("2") || cmd.Contains("second")) && bedroom2)
            {
                waitingFor = "";
                NavigateTo(bedroom2);
                return;
            }

            Debug.Log("Please say bedroom one or bedroom two.");
            return;
        }

        if (waitingFor == "bathroom")
        {
            if ((cmd.Contains("one") || cmd.Contains("1") || cmd.Contains("first")) && bathroom1)
            {
                waitingFor = "";
                NavigateTo(bathroom1);
                return;
            }

            if ((cmd.Contains("two") || cmd.Contains("2") || cmd.Contains("second")) && bathroom2)
            {
                waitingFor = "";
                NavigateTo(bathroom2);
                return;
            }

            if ((cmd.Contains("three") || cmd.Contains("3") || cmd.Contains("third")) && bathroom3)
            {
                waitingFor = "";
                NavigateTo(bathroom3);
                return;
            }

            if ((cmd.Contains("four") || cmd.Contains("4") || cmd.Contains("fourth")) && bathroom4)
            {
                waitingFor = "";
                NavigateTo(bathroom4);
                return;
            }

            Debug.Log("Please say bathroom one, two, three, or four.");
            return;
        }

        if (waitingFor == "upstairsBathroom")
        {
            if ((cmd.Contains("one") || cmd.Contains("1") || cmd.Contains("first")) && upstairsBathroom1)
            {
                waitingFor = "";
                NavigateUpstairsSmart(upstairsBathroom1);
                return;
            }

            if ((cmd.Contains("two") || cmd.Contains("2") || cmd.Contains("second")) && upstairsBathroom2)
            {
                waitingFor = "";
                NavigateUpstairsSmart(upstairsBathroom2);
                return;
            }

            Debug.Log("Please say upstairs bathroom one or upstairs bathroom two.");
            return;
        }

        if (cmd.Contains("go to") || cmd.StartsWith("go "))
        {
            if ((cmd.Contains("upstairs bedroom") || cmd.Contains("upper bedroom")) && upstairsBedroom)
            {
                NavigateUpstairsSmart(upstairsBedroom);
                return;
            }

            if ((cmd.Contains("upstairs office") || cmd.Contains("upper office")) && upstairsOffice)
            {
                NavigateUpstairsSmart(upstairsOffice);
                return;
            }

            if ((cmd.Contains("upstairs bathroom one") || cmd.Contains("upstairs bathroom 1") ||
                 cmd.Contains("upper bathroom one") || cmd.Contains("upper bathroom 1") ||
                 cmd.Contains("upstairs toilet one") || cmd.Contains("upstairs toilet 1")) && upstairsBathroom1)
            {
                NavigateUpstairsSmart(upstairsBathroom1);
                return;
            }

            if ((cmd.Contains("upstairs bathroom two") || cmd.Contains("upstairs bathroom 2") ||
                 cmd.Contains("upper bathroom two") || cmd.Contains("upper bathroom 2") ||
                 cmd.Contains("upstairs toilet two") || cmd.Contains("upstairs toilet 2")) && upstairsBathroom2)
            {
                NavigateUpstairsSmart(upstairsBathroom2);
                return;
            }

            if (cmd.Contains("upstairs bathroom") || cmd.Contains("upper bathroom") ||
                cmd.Contains("upstairs toilet") || cmd.Contains("upper toilet"))
            {
                waitingFor = "upstairsBathroom";
                Debug.Log("Which upstairs bathroom? Say upstairs bathroom one or upstairs bathroom two.");
                return;
            }

            if (cmd.Contains("kitchen") && kitchen)
            {
                NavigateTo(kitchen);
                return;
            }

            if ((cmd.Contains("living room") || cmd.Contains("living")) && livingRoom)
            {
                NavigateTo(livingRoom);
                return;
            }

            if (cmd.Contains("office") && office)
            {
                NavigateTo(office);
                return;
            }

            if ((cmd.Contains("bedroom one") || cmd.Contains("bedroom 1") || cmd.Contains("first bedroom")) && bedroom1)
            {
                NavigateTo(bedroom1);
                return;
            }

            if ((cmd.Contains("bedroom two") || cmd.Contains("bedroom 2") || cmd.Contains("second bedroom")) && bedroom2)
            {
                NavigateTo(bedroom2);
                return;
            }

            if (cmd.Contains("bedroom"))
            {
                waitingFor = "bedroom";
                Debug.Log("Which bedroom? Say bedroom one or bedroom two.");
                return;
            }

            if ((cmd.Contains("bathroom one") || cmd.Contains("bathroom 1") || cmd.Contains("first bathroom") ||
                 cmd.Contains("toilet one") || cmd.Contains("toilet 1")) && bathroom1)
            {
                NavigateTo(bathroom1);
                return;
            }

            if ((cmd.Contains("bathroom two") || cmd.Contains("bathroom 2") || cmd.Contains("second bathroom") ||
                 cmd.Contains("toilet two") || cmd.Contains("toilet 2")) && bathroom2)
            {
                NavigateTo(bathroom2);
                return;
            }

            if ((cmd.Contains("bathroom three") || cmd.Contains("bathroom 3") || cmd.Contains("third bathroom") ||
                 cmd.Contains("toilet three") || cmd.Contains("toilet 3")) && bathroom3)
            {
                NavigateTo(bathroom3);
                return;
            }

            if ((cmd.Contains("bathroom four") || cmd.Contains("bathroom 4") || cmd.Contains("fourth bathroom") ||
                 cmd.Contains("toilet four") || cmd.Contains("toilet 4")) && bathroom4)
            {
                NavigateTo(bathroom4);
                return;
            }

            if (cmd.Contains("bathroom") || cmd.Contains("toilet"))
            {
                waitingFor = "bathroom";
                Debug.Log("Which bathroom? Say bathroom one, two, three, or four.");
                return;
            }
        }

        var timeMatch = Regex.Match(cmd, @"\b(forward|back|backward)\b.*\bfor\s+(\d+(\.\d+)?)\s*(second|seconds|sec|secs)\b");
        if (timeMatch.Success)
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            float seconds = ParseFloat(timeMatch.Groups[2].Value);
            float dir = timeMatch.Groups[1].Value.Contains("back") ? -1f : 1f;
            robot.MoveForSeconds(seconds, dir);
            return;
        }

        var distMatch = Regex.Match(cmd, @"\b(move\s+)?(forward|back|backward)\b.*\b(\d+(\.\d+)?)\s*(m|meter|meters)\b");
        if (distMatch.Success)
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            float meters = ParseFloat(distMatch.Groups[3].Value);
            float dir = distMatch.Groups[2].Value.Contains("back") ? -1f : 1f;
            robot.MoveDistance(meters, dir);
            return;
        }

        var turnMatch = Regex.Match(cmd, @"\b(turn\s+)?(left|right)\b.*\b(\d+(\.\d+)?)\s*(deg|degree|degrees)\b");
        if (turnMatch.Success)
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            float deg = ParseFloat(turnMatch.Groups[3].Value);
            float dir = turnMatch.Groups[2].Value == "left" ? -1f : 1f;
            robot.TurnAngle(deg, dir);
            return;
        }

        if (cmd.Contains("forward"))
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            robot.SetTurn(0);
            robot.SetForward(1);
            return;
        }

        if (cmd.Contains("back"))
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            robot.SetTurn(0);
            robot.SetForward(-1);
            return;
        }

        if (cmd.Contains("left"))
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            robot.SetForward(0);
            robot.SetTurn(-1);
            return;
        }

        if (cmd.Contains("right"))
        {
            if (agent && agent.isOnNavMesh) agent.ResetPath();

            robot.SetForward(0);
            robot.SetTurn(1);
            return;
        }

        Debug.Log("No command matched. Please try again!");
    }

    float ParseFloat(string s)
    {
        return float.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    void NavigateTo(Transform target)
    {
        robot.Stop();

        if (!agent)
        {
            Debug.LogError("No NavMeshAgent found on robot.");
            return;
        }

        if (!agent.isOnNavMesh)
        {
            Debug.LogError("Robot is not on the NavMesh. Move the robot onto the blue baked area.");
            return;
        }

        NavMeshHit hit;

        if (NavMesh.SamplePosition(target.position, out hit, 2.0f, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
            Debug.Log($"Navigating to {target.name}");
        }
        else
        {
            Debug.LogError($"{target.name} is not on the NavMesh. Move the waypoint onto the blue baked area.");
        }
    }

    bool IsRobotNearUpstairs()
    {
        if (!upstairsLanding) return false;

        float yDifference = Mathf.Abs(robot.transform.position.y - upstairsLanding.position.y);

        return yDifference < 1.0f;
    }

    void NavigateUpstairsSmart(Transform destination)
    {
        if (IsRobotNearUpstairs())
        {
            NavigateTo(destination);
        }
        else
        {
            WarpThenNavigate(upstairsLanding, destination);
        }
    }

    void WarpThenNavigate(Transform landingPoint, Transform destination)
    {
        robot.Stop();

        if (!agent)
        {
            Debug.LogError("No NavMeshAgent found.");
            return;
        }

        if (!landingPoint || !destination)
        {
            Debug.LogError("Landing point or upstairs destination is missing.");
            return;
        }

        NavMeshHit landingHit;
        NavMeshHit destinationHit;

        if (!NavMesh.SamplePosition(landingPoint.position, out landingHit, 2f, NavMesh.AllAreas))
        {
            Debug.LogError($"{landingPoint.name} is not on the NavMesh.");
            return;
        }

        if (!NavMesh.SamplePosition(destination.position, out destinationHit, 2f, NavMesh.AllAreas))
        {
            Debug.LogError($"{destination.name} is not on the NavMesh.");
            return;
        }

        agent.Warp(landingHit.position);
        agent.SetDestination(destinationHit.position);

        Debug.Log($"Moved upstairs and navigating to {destination.name}");
    }

}