using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class TurtleBotDrive : MonoBehaviour
{
    [Header("References")]
    public Transform forwardRef;
    public Transform yawAxisRef;

    [Header("Speeds")]
    public float moveSpeed = 1.2f;
    public float turnSpeed = 120f;

    [Header("Live Commands (set by voice/UI)")]
    [Range(-1, 1)] public float forwardCmd = 0f;
    [Range(-1, 1)] public float turnCmd = 0f;

    Rigidbody rb;
    Coroutine activeRoutine;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    void FixedUpdate()
    {
        // If Rigidbody is kinematic, NavMeshAgent is controlling movement.
        // So do not set linearVelocity or angularVelocity.
        if (rb.isKinematic)
        {
            return;
        }

        Transform fRef = forwardRef != null ? forwardRef : transform;
        Transform yRef = yawAxisRef != null ? yawAxisRef : transform;

        Vector3 yawAxis = yRef.up.normalized;
        Vector3 fwd = fRef.forward;

        Vector3 flatForward = Vector3.ProjectOnPlane(fwd, yawAxis).normalized;

        if (flatForward.sqrMagnitude < 0.0001f)
        {
            flatForward = Vector3.ProjectOnPlane(transform.forward, yawAxis).normalized;
        }

        Vector3 v = rb.linearVelocity;
        Vector3 desired = flatForward * (forwardCmd * moveSpeed);

        rb.linearVelocity = new Vector3(desired.x, v.y, desired.z);

        float yawRateRad = Mathf.Deg2Rad * (turnCmd * turnSpeed);
        rb.angularVelocity = yawAxis * yawRateRad;
    }
    
    public void Stop()
    {
        forwardCmd = 0f;
        turnCmd = 0f;

        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
        }

        activeRoutine = null;

        // Only reset velocity if Rigidbody is not kinematic
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    public void SetForward(float v)
    {
        forwardCmd = Mathf.Clamp(v, -1f, 1f);
    }

    public void SetTurn(float v)
    {
        turnCmd = Mathf.Clamp(v, -1f, 1f);
    }

    public void MoveForSeconds(float seconds, float direction01)
    {
        Stop();

        if (rb.isKinematic)
        {
            Debug.LogWarning("MoveForSeconds ignored because Rigidbody is kinematic. Use NavMesh navigation instead.");
            return;
        }

        activeRoutine = StartCoroutine(CoMoveForSeconds(seconds, direction01));
    }

    IEnumerator CoMoveForSeconds(float seconds, float direction01)
    {
        SetTurn(0f);
        SetForward(Mathf.Sign(direction01));

        float t = 0f;

        while (t < seconds)
        {
            t += Time.deltaTime;
            yield return null;
        }

        Stop();
    }

    public void MoveDistance(float meters, float direction01)
    {
        Stop();

        if (rb.isKinematic)
        {
            Debug.LogWarning("MoveDistance ignored because Rigidbody is kinematic. Use NavMesh navigation instead.");
            return;
        }

        activeRoutine = StartCoroutine(CoMoveDistance(meters, direction01));
    }

    IEnumerator CoMoveDistance(float meters, float direction01)
    {
        Transform fRef = forwardRef != null ? forwardRef : transform;
        Transform yRef = yawAxisRef != null ? yawAxisRef : transform;

        Vector3 yawAxis = yRef.up.normalized;
        Vector3 flatForward = Vector3.ProjectOnPlane(fRef.forward, yawAxis).normalized;

        Vector3 start = rb.position;
        float target = Mathf.Abs(meters);

        SetTurn(0f);
        SetForward(Mathf.Sign(direction01));

        while (Vector3.ProjectOnPlane(rb.position - start, yawAxis).magnitude < target)
        {
            yield return null;
        }

        Stop();
    }

    public void TurnAngle(float degrees, float direction01)
    {
        Stop();

        if (rb.isKinematic)
        {
            Debug.LogWarning("TurnAngle ignored because Rigidbody is kinematic. Use NavMesh navigation instead.");
            return;
        }

        activeRoutine = StartCoroutine(CoTurnAngle(degrees, direction01));
    }

    IEnumerator CoTurnAngle(float degrees, float direction01)
    {
        Transform yRef = yawAxisRef != null ? yawAxisRef : transform;
        Vector3 yawAxis = yRef.up.normalized;

        float target = Mathf.Abs(degrees);
        float turned = 0f;

        SetForward(0f);
        SetTurn(Mathf.Sign(direction01));

        while (turned < target)
        {
            float yawDegPerSec = Mathf.Rad2Deg * Vector3.Dot(rb.angularVelocity, yawAxis);
            turned += Mathf.Abs(yawDegPerSec) * Time.deltaTime;
            yield return null;
        }

        Stop();
    }
}