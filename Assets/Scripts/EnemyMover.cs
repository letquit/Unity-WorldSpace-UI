using UnityEngine;

public class EnemyMover : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float moveRadius = 5f;      // 以起始位置为中心的移动范围半径
    [SerializeField] private float waitTime = 1.5f;       // 到达目标后的停顿时间

    [Header("Debug")]
    [SerializeField] private bool drawGizmos = true;

    private Vector3 originPos;         // 起始位置（随机范围的圆心）
    private Vector3 targetPos;         // 当前目标点
    private float waitTimer;
    private bool isWaiting;
    private bool isPaused;
    private Rigidbody rb;

    private void Start()
    {
        originPos = transform.position;
        rb = GetComponent<Rigidbody>();
        PickNewTarget();
    }

    private void Update()
    {
        if (isPaused) return;

        if (isWaiting)
        {
            waitTimer -= Time.deltaTime;
            if (waitTimer <= 0f)
            {
                isWaiting = false;
                PickNewTarget();
            }
            return;
        }

        // 朝目标移动
        Vector3 direction = (targetPos - transform.position).normalized;
        direction.y = 0f; // 保持平面移动

        if (direction != Vector3.zero)
        {
            // 旋转面向移动方向
            Quaternion targetRotation = Quaternion.LookRotation(direction);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, 360f * Time.deltaTime);
        }

        if (rb && rb.isKinematic)
            rb.MovePosition(transform.position + direction * moveSpeed * Time.deltaTime);
        else
            transform.position += direction * moveSpeed * Time.deltaTime;

        // 到达目标 → 等待
        if (Vector3.Distance(transform.position, targetPos) < 0.1f)
        {
            isWaiting = true;
            waitTimer = waitTime;
        }
    }

    private void PickNewTarget()
    {
        // 在 originPos 周围 moveRadius 范围内的随机点（只考虑 XZ 平面）
        Vector2 randomCircle = Random.insideUnitCircle * moveRadius;
        targetPos = new Vector3(
            originPos.x + randomCircle.x,
            originPos.y,
            originPos.z + randomCircle.y
        );
    }

    public void Pause()
    {
        isPaused = true;
    }

    public void Resume()
    {
        isPaused = false;
    }

    private void OnDrawGizmosSelected()
    {
        if (!drawGizmos) return;

        Gizmos.color = new Color(0f, 1f, 0f, 0.15f);
        Gizmos.DrawSphere(originPos == Vector3.zero ? transform.position : originPos, moveRadius);

        if (Application.isPlaying)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawSphere(targetPos, 0.3f);
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(transform.position, targetPos);
        }
    }
}