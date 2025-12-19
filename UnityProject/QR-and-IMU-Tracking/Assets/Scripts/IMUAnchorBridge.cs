using UnityEngine;

public class IMUAnchorBridge : MonoBehaviour
{
    private IMUOrientationController _imuController;

    [Header("Sync Settings")]
    [Tooltip("How often to sync the IMU to the QR (seconds)")]
    public float syncInterval = 0.1f;
    private float _nextSyncTime = 0f;

    private Vector3 _lastPos;
    private Quaternion _lastRot;

    void Start()
    {
        _imuController = FindObjectOfType<IMUOrientationController>();
    }

    void Update()
    {
        if (_imuController == null) return;

        // 1. Only sync if the QR code has actually moved/rotated significantly
        // or if enough time has passed. This stops the NaN feedback loop.
        float posDiff = Vector3.Distance(transform.position, _lastPos);
        float rotDiff = Quaternion.Angle(transform.rotation, _lastRot);

        if (Time.time > _nextSyncTime || posDiff > 0.01f || rotDiff > 1.0f)
        {
            _imuController.UpdateFromQRCode(transform.position, transform.rotation);

            // Update cache
            _lastPos = transform.position;
            _lastRot = transform.rotation;
            _nextSyncTime = Time.time + syncInterval;
        }
    }
}
