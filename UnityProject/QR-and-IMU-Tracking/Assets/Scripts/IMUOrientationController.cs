using UnityEngine;
using UnityEngine.InputSystem;
using System.Collections.Concurrent;
using System;
using UnityEditor;

public class IMUOrientationController : MonoBehaviour
{
    [Header("Hardware Link")]
    public IMUReceiver imuReceiver;
    public Transform targetObject;

    [Header("AHRS Settings")]
    public float sensorRate = 416f;
    [Tooltip("Correction strength. 0.02 is smooth, 0.1 is snappy.")]
    public float kp = 0.02f;

    [Header("Smoothing & Drift")]
    public float gyroDeadzone = 0.2f;
    [Tooltip("Threshold in degrees to trigger a QR snap")]
    public float rotationSnapThreshold = 3.0f;
    [Range(0, 1)] public float smoothFactor = 0.2f;
    [Range(0, 1)] public float driftDamping = 0.05f;

    [Header("Axis Inversion")]
    public bool invertX = false; // Set based on your forward/back test
    public bool invertY = true; // Should be true if stationary Y is positive
    public bool invertZ = false;

    [Header("Position Offset")]
    [Range(-0.1f, 0.1f)] public float offsetX;
    [Range(-0.1f, 0.1f)] public float offsetY;
    [Range(-0.1f, 0.1f)] public float offsetZ;

    public bool qrRotationEnabled = false;

    private Quaternion q = Quaternion.identity;
    private Quaternion previousWorldRotation = Quaternion.identity;
    private Quaternion calibrationOffset = Quaternion.identity;
    private bool isCalibrated = false;
    private bool calibrateOnStart = true;

    void Start()
    {
        q = Quaternion.identity;
        calibrationOffset = Quaternion.identity;
        isCalibrated = false;

        if (imuReceiver == null)
            Debug.LogError("Please assign IMUReceiver in the Inspector!");
    }

    void Update()
    {
        // 1. INPUT SYSTEM: RESET KEY (SPACEBAR)
        if (Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            ResetOrientation();
            Debug.Log("IMU Reset and Re-Calibrating...");
        }

        if (imuReceiver == null) return;

        bool hasNewData = imuReceiver.DataQueue.Count > 0;

        // 2. DRAIN THE HIGH-SPEED QUEUE
        while (imuReceiver.DataQueue.TryDequeue(out string incomingIMUString))
        {
            Vector3 acc, gyro, _;
            if (ParseIMU(incomingIMUString, out acc, out gyro))
            {
                // Pre-Process
                Debug.Log($"[RAW] Acc: {acc.x:F2},{acc.y:F2},{acc.z:F2} | Gyro: {gyro.x:F2},{gyro.y:F2},{gyro.z:F2}");
                acc = RemapAxes(acc);
                gyro = RemapAxes(gyro); // Adafruit library sends Radians - no conversion needed
                // Debug.Log("remapped acc: " + acc);
                // Debug.Log("remapped gyro: " + gyro);
                Debug.Log($"[REMAP] Acc: {acc.x:F2},{acc.y:F2},{acc.z:F2} | Gyro: {gyro.x:F2},{gyro.y:F2},{gyro.z:F2}");

                // Apply Deadzone to kill sensor noise
                if (gyro.magnitude < gyroDeadzone) gyro = Vector3.zero;

                if (acc.sqrMagnitude > 0.01f) acc.Normalize();

                // Auto-Leveling Calibration
                if (calibrateOnStart && !isCalibrated)
                {
                    calibrationOffset = CalibrateFromAccelerometer(acc);
                    isCalibrated = true;
                }

                // Integrate Math
                float dt = 1f / sensorRate;
                q = MahonyUpdateAccelOnly(q, gyro, acc, kp, dt);
            }
        }

        // 3. APPLY TO TRANSFORM
        if (targetObject != null)
        {
            // Visual Slerp for smoothness
            Quaternion finalRotation = calibrationOffset * q;
            Debug.Log($"[FINAL] Pitch: {finalRotation.x:F1}, Yaw: {finalRotation.y:F1}, Roll: {finalRotation.z:F1}");

            // Draw the IMU's raw understanding of the world in the Scene View
            targetObject.rotation = Quaternion.Slerp(targetObject.rotation, finalRotation, smoothFactor);
            Debug.Log($"[FINAL - SLERPED] Pitch: {targetObject.rotation.x:F1}, Yaw: {targetObject.rotation.y:F1}, Roll: {targetObject.rotation.z:F1}");

            // Drift Dampener: Gently freeze if no motion is detected
            if (!hasNewData && isCalibrated)
            {
                q = Quaternion.Slerp(q, q, driftDamping);
            }

            DrawVRDebugAxes();
        }
    }

    private void DrawVRDebugAxes()
    {
        // These will be visible in the headset IF you have
        // "Gizmos" enabled in the game view, but for Quest,
        // it's better to use lines that work in-build:

        float lineLength = 0.2f;
        Vector3 pos = targetObject.position;

        // Draw the IMU's raw 'q' orientation (before QR offset)
        Debug.DrawRay(pos, q * Vector3.right * lineLength, Color.red);     // IMU Right
        Debug.DrawRay(pos, q * Vector3.up * lineLength, Color.green);      // IMU Up
        Debug.DrawRay(pos, q * Vector3.forward * lineLength, Color.blue); // IMU Forward
    }

    public void UpdateFromQRCode(Vector3 worldPos, Quaternion worldRot)
    {
        Vector3 sliderOffset = new Vector3(offsetX, offsetY, offsetZ);
        targetObject.position = worldPos + sliderOffset;

        if (qrRotationEnabled)
        {
            float angleDiff = Quaternion.Angle(previousWorldRotation, worldRot);

            if (!isCalibrated || angleDiff > rotationSnapThreshold)
            {
                // Reset the 'drift gap' between IMU and World
                calibrationOffset = worldRot * Quaternion.Inverse(q);
                previousWorldRotation = worldRot;
                isCalibrated = true;
                Debug.Log($"QR Waypoint Snapped: {angleDiff:F2} degrees");
            }
        }
    }

    private Vector3 RemapAxes(Vector3 v)
    {
        // Unity X = Sensor X
        // Unity Y = Sensor Z (Gravity)
        // Unity Z = Sensor Y
        float unityX = v.x;
        float unityY = v.z;
        float unityZ = v.y;

        return new Vector3(
            invertX ? -unityX : unityX,
            invertY ? -unityY : unityY,
            invertZ ? -unityZ : unityZ
        );
    }

    private bool ParseIMU(string s, out Vector3 acc, out Vector3 gyro)
    {
        acc = gyro = Vector3.zero;
        try {
            string[] parts = s.Split(';');
            foreach (string p in parts) {
                if (p.StartsWith("A:")) acc = ParseTriplet(p.Substring(2));
                else if (p.StartsWith("G:")) gyro = ParseTriplet(p.Substring(2));
            }
            return true;
        } catch { return false; }
    }

    private Vector3 ParseTriplet(string t)
    {
        string[] v = t.Split(',');
        return new Vector3(float.Parse(v[0]), float.Parse(v[1]), float.Parse(v[2]));
    }

    private Quaternion CalibrateFromAccelerometer(Vector3 acc)
    {
        // Find the tilt needed to make 'acc' point straight down
        Quaternion tiltCorrection = Quaternion.FromToRotation(acc, Vector3.down);
        return tiltCorrection;
    }

    private Quaternion MahonyUpdateAccelOnly(Quaternion q, Vector3 gyro, Vector3 acc, float kp, float dt)
    {
        Vector3 refGravity = new Vector3(0, -1, 0);
        Quaternion qInv = Quaternion.Inverse(q);
        Vector3 accWorld = qInv * acc;

        Vector3 eAcc = Vector3.Cross(accWorld, refGravity);
        Vector3 errorBody = q * eAcc;

        Vector3 gyroCorrected = gyro + kp * errorBody;

        Quaternion qDot = new Quaternion(
            0.5f * (gyroCorrected.x * q.w + gyroCorrected.y * q.z - gyroCorrected.z * q.y),
            0.5f * (-gyroCorrected.x * q.z + gyroCorrected.y * q.w + gyroCorrected.z * q.x),
            0.5f * (gyroCorrected.x * q.y - gyroCorrected.y * q.x + gyroCorrected.z * q.w),
            0.5f * (-gyroCorrected.x * q.x - gyroCorrected.y * q.y - gyroCorrected.z * q.z)
        );

        q.x += qDot.x * dt; q.y += qDot.y * dt; q.z += qDot.z * dt; q.w += qDot.w * dt;
        q.Normalize();
        return q;
    }

    public void ResetOrientation()
    {
        // 1. COMPLETELY flush the internal quaternion to "North/Up"
        q = Quaternion.identity;

        // 2. Clear the queue so we don't process "old" movement packets
        // that happened while we were hitting the reset key.
        while (imuReceiver.DataQueue.TryDequeue(out _)) { }

        // 3. Signal for a fresh calibration
        isCalibrated = false;

        Debug.Log("Resetting to ABSOLUTE front. Ensure sensor is square to you.");
    }

    private void OnDrawGizmos()
    {
        if (targetObject == null) return;

        // We draw these based on 'q' (the IMU's internal orientation)
        // to see if the IMU math is correct before the QR offset is applied.

        Matrix4x4 rotationMatrix = Matrix4x4.TRS(targetObject.position, q, Vector3.one);
        Gizmos.matrix = rotationMatrix;

        // Draw the axes (Red = X, Green = Y, Blue = Z)
        Gizmos.color = Color.red;
        Gizmos.DrawRay(Vector3.zero, Vector3.right * 0.5f);

        Gizmos.color = Color.green;
        Gizmos.DrawRay(Vector3.zero, Vector3.up * 0.5f);

        Gizmos.color = Color.blue;
        Gizmos.DrawRay(Vector3.zero, Vector3.forward * 0.5f);

        // Reset matrix so we don't mess up other Gizmos
        Gizmos.matrix = Matrix4x4.identity;
    }
}
