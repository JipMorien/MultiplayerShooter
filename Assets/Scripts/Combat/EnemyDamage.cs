using UnityEngine;
using UnityEngine.AI;
using System.Collections;

public class EnemyDamage : MonoBehaviour
{
    [SerializeField] private float damage = 10f;
    [SerializeField] private float fireRate = 1f;
    [SerializeField] private float range = 15f;

    [SerializeField] private Transform muzzlePoint;
    [SerializeField] private LineRenderer tracer;
    [SerializeField] private float tracerDuration = 0.08f;

    [SerializeField] private float stoppingDistance = 8f;
    [SerializeField] private float detectionRange = 25f;
    private Vector3 lastKnownPosition;
    private bool hasLastKnownPosition;

    private NavMeshAgent agent;

    private Transform player;
    private Health playerHealth;
    private float nextFireTime;

    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        agent.stoppingDistance = stoppingDistance;

        GameObject playerObject =
            GameObject.FindGameObjectWithTag("Player");

        if (playerObject != null)
        {
            player = playerObject.transform;
            playerHealth =
                playerObject.GetComponent<Health>();
        }
    }

    private void Update()
    {
        if (player == null || playerHealth == null)
            return;

        float distance = Vector3.Distance(
            transform.position,
            player.position
        );

        if (distance > detectionRange)
        {
            if (agent != null && agent.isOnNavMesh)
            {
                agent.ResetPath();
            }

            return;
        }

        MoveTowardsPlayer();
        LookAtPlayer();

        if (distance <= range &&
            CanSeePlayer() &&
            Time.time >= nextFireTime &&
            !playerHealth.IsDead)
        {
            Shoot();

            nextFireTime =
                Time.time + (1f / fireRate);
        }
    }
    private void MoveToLastKnownPosition()
    {
        if (agent == null || !agent.isOnNavMesh)
            return;

        agent.SetDestination(lastKnownPosition);

        float distance =
            Vector3.Distance(
                transform.position,
                lastKnownPosition
            );

        if (distance <= stoppingDistance)
        {
            agent.ResetPath();
            hasLastKnownPosition = false;
        }
    }

    private void MoveTowardsPlayer()
    {
        if (player == null || agent == null)
            return;

        if (!agent.isOnNavMesh)
            return;

        agent.SetDestination(player.position);
    }

    private void LookAtPlayer()
    {
        Vector3 direction =
            player.position - transform.position;

        direction.y = 0f;

        if (direction != Vector3.zero)
        {
            transform.rotation =
                Quaternion.LookRotation(direction);
        }
    }

    private bool CanSeePlayer()
    {
        Vector3 origin =
            transform.position + Vector3.up * 1f;

        Vector3 target =
            player.position + Vector3.up * 0.5f;

        Vector3 direction =
            (target - origin).normalized;

        float distanceToPlayer =
            Vector3.Distance(origin, target);

        if (Physics.Raycast(
                origin,
                direction,
                out RaycastHit hit,
                distanceToPlayer))
        {
            return hit.collider.CompareTag("Player");
        }

        return false;
    }
    
    private void Shoot()
    {
        Vector3 origin =
            transform.position + Vector3.up * 1f;

        Vector3 target =
            player.position + Vector3.up * 0.5f;

        Vector3 direction =
            (target - origin).normalized;

        if (Physics.Raycast(
                origin,
                direction,
                out RaycastHit hit,
                range))
        {
            Health health =
                hit.collider.GetComponentInParent<Health>();

            if (health != null)
            {
                health.TakeDamage(damage);
            }

            if (tracer != null && muzzlePoint != null)
            {
                StartCoroutine(
                    ShowTracer(
                        muzzlePoint.position,
                        hit.point
                    )
                );
            }
        }
    }

    private IEnumerator ShowTracer(
        Vector3 startPoint,
        Vector3 endPoint)
    {
        tracer.enabled = true;

        tracer.SetPosition(0, startPoint);
        tracer.SetPosition(1, endPoint);

        yield return new WaitForSeconds(
            tracerDuration
        );

        tracer.enabled = false;
    }
}