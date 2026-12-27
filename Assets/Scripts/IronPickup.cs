using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

internal static class IronPickup
{
    internal static void Drop(Vector3 position, Transform player)
    {
        if (!player || !player.TryGetComponent<PlayerEquipment>(out var inventory)) return;
        int count = Random.Range(1, 4);
        Vector3 toward = Vector3.ProjectOnPlane(position - player.position, Vector3.up).normalized;
        if (toward.sqrMagnitude < .01f) toward = player.forward;
        Vector3 side = Vector3.Cross(Vector3.up, toward);
        float firstSide = Random.value < .5f ? -1 : 1;
        float range = Vector3.Distance(player.position, new Vector3(position.x, player.position.y, position.z));
        for (int i = 0; i < count; i++)
        {
            // Alternate sides of the miner and pitch a third piece a little farther out.
            float sign = i == 1 ? -firstSide : firstSide;
            Vector3 start = player.position + toward * Mathf.Clamp(range * .48f, .20f, .72f)
                + side * (.25f * sign) + Vector3.up * .62f;
            Vector3 landing = player.position + side * (sign * Random.Range(1.05f, 1.32f))
                - toward * (i == 2 ? .72f : Random.Range(.04f, .29f));
            // Aim a short ballistic toss at the slope, leaving a beat before pickup.
            if (Physics.Raycast(landing + Vector3.up * 1.3f, Vector3.down, out var floor, 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && floor.normal.y > .45f)
                landing.y = floor.point.y;
            float time = Random.Range(.38f, .43f);
            Vector3 launch = (landing + Vector3.up * .08f - start) / time - Physics.gravity * (.5f * time);
            var piece = new GameObject("Iron");
            SceneManager.MoveGameObjectToScene(piece, player.gameObject.scene);
            piece.transform.SetPositionAndRotation(start, Random.rotation);
            IronDeposit.AddChunk(piece.transform);
            inventory.StartCoroutine(ResourcePickup.Collect(piece.transform, inventory, i, inventory.TryCollectIron,
                launch: launch));
        }
    }
}

// Both resources reserve inventory space before flight and remain on the ground if full.
internal static class ResourcePickup
{
    internal static IEnumerator Collect(Transform piece, PlayerEquipment player, int index,
        System.Func<bool, bool> store, float pickupDelay = .5f, float flightSeconds = .32f,
        float staggerSeconds = .026f, float arcHeight = .65f, Vector3? launch = null)
    {
        Vector3 velocity = launch ?? Random.insideUnitSphere * .6f + Vector3.up * Random.Range(.7f, 1.4f);
        Vector3 spin = Random.onUnitSphere * 220;
        float age = 0;
        bool landed = false;
        bool waiting = false;
        while (piece && player)
        {
            // Reserve space before flight. If full, finish dropping to the ground.
            if (age >= pickupDelay && !waiting)
            {
                if (store(true)) break;
                waiting = true;
            }
            if (waiting && (landed || age >= pickupDelay + 2f)) break;
            float dt = Time.deltaTime;
            age += dt;
            if (!landed)
            {
                velocity += Physics.gravity * dt;
                Vector3 move = velocity * dt;
                if (Physics.SphereCast(piece.position, .075f, move.normalized, out var hit, move.magnitude,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y > .45f)
                {
                    piece.position = hit.point + hit.normal * .079f;
                    Vector3 along = Vector3.ProjectOnPlane(piece.up, hit.normal);
                    if (along.sqrMagnitude > .001f) piece.rotation = Quaternion.LookRotation(hit.normal, along);
                    landed = true;
                }
                else
                {
                    piece.position += move;
                    piece.Rotate(spin * dt, Space.World);
                }
            }
            yield return null;
        }
        if (!piece || !player) yield break;
        if (waiting)
        {
            var retry = new WaitForSeconds(.5f);
            while (true)
            {
                yield return retry;
                if (!piece || !player) yield break;
                if ((player.transform.position - piece.position).sqrMagnitude <= 16f &&
                    store(false)) break;
            }
        }
        Vector3 from = piece.position;
        float duration = flightSeconds + index * staggerSeconds;
        for (float t = 0; t < 1 && piece; t += Time.deltaTime / duration)
        {
            float f = t * t;
            piece.position = Vector3.Lerp(from, player.transform.position + Vector3.up * .95f, f)
                + Vector3.up * (arcHeight * Mathf.Sin(Mathf.PI * t));
            piece.localScale = Vector3.one * (1 - f * .9f);
            piece.Rotate(spin * Time.deltaTime, Space.World);
            yield return null;
        }
        if (!piece || !player) yield break;
        Object.Destroy(piece.gameObject);
    }
}
