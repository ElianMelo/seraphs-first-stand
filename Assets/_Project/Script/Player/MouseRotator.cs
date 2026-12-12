using UnityEngine;
using UnityEngine.AI;

public class MouseRotator : MonoBehaviour
{
    private NavMeshAgent _agent;
    public Vector2 _move;
    public Vector2 _look;
    public float aimValue;
    public float fireValue;

    public Vector3 nextPosition;
    public Quaternion nextRotation;

    public float rotationPower = 3f;
    public float rotationLerp = 0.5f;

    private float initialRotationPower;

    public float speed = 1f;

    [Header("Pitch (negative looks up)")]
    public float startPitch = -22f;
    public float minPitch = -65f;
    public float maxPitch = 12f;
    // public Transform playerTransform;

    public static MouseRotator Instance;

    private void Awake()
    {
        Instance = this;
    }

    private void Start()
    {
        initialRotationPower = rotationPower;
        var start = transform.eulerAngles;
        transform.rotation = Quaternion.Euler(startPitch, start.y, 0f);
        Cursor.lockState = CursorLockMode.Locked;
    }

    public void SetupRotationPower(float power)
    {
        power += 0.5f;
        rotationPower = initialRotationPower * power;
    }

    private void FixedUpdate()
    {
        //if (!SystemManager.Instance.GameStarted) return;
        if (Input.GetKeyDown(KeyCode.F))
        {
            Cursor.lockState = Cursor.lockState == CursorLockMode.Locked ? CursorLockMode.None : CursorLockMode.Locked;
        }
        _look = new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y") * -1);
        #region Player Based Rotation

        //Move the player based on the X input on the controller
        //transform.rotation *= Quaternion.AngleAxis(_look.x * rotationPower, Vector3.up);

        #endregion

        #region Follow Transform Rotation

        //Rotate the Follow Target transform based on the input
        transform.rotation *= Quaternion.AngleAxis(_look.x * rotationPower, Vector3.up);

        #endregion

        #region Vertical Rotation
        transform.rotation *= Quaternion.AngleAxis(_look.y * rotationPower, Vector3.right);

        var angles = transform.localEulerAngles;
        angles.z = 0;

        var angle = transform.localEulerAngles.x;

        //Clamp the Up/Down rotation
        float signed = angle > 180f ? angle - 360f : angle;
        angles.x = Mathf.Clamp(signed, minPitch, maxPitch);


        transform.localEulerAngles = angles;
        #endregion


        nextRotation = Quaternion.Lerp(transform.rotation, nextRotation, Time.deltaTime * rotationLerp);

        if (_move.x == 0 && _move.y == 0)
        {
            nextPosition = transform.position;

            if (aimValue == 1)
            {
                //Set the player rotation based on the look transform
                transform.rotation = Quaternion.Euler(0, transform.rotation.eulerAngles.y, 0);
                //reset the y rotation of the look transform
                transform.localEulerAngles = new Vector3(angles.x, 0, 0);
            }

            return;
        }
        float moveSpeed = speed / 100f;
        Vector3 position = (transform.forward * _move.y * moveSpeed) + (transform.right * _move.x * moveSpeed);
        nextPosition = transform.position + position;


        //Set the player rotation based on the look transform
        // playerTransform.rotation = Quaternion.Euler(0, transform.rotation.eulerAngles.y, 0);
        //reset the y rotation of the look transform
        transform.localEulerAngles = new Vector3(angles.x, 0, 0);
    }

}
