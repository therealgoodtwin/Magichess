using System.Collections;
using System.Collections.Generic;
using GameSeed;
using RayFire;
using UnityEngine;

/// <summary>
/// Added by a Pawn Holder to each of the player's pieces it seats. If the
/// piece is destroyed with lives still left, its fragments lie where they
/// fell for a moment, then fly back together - the break in reverse - on the
/// holder it started the battle on. What's left standing there is only for
/// show: it can't be clicked or deployed again.
///
/// A piece that was never in a Pawn Case (one summoned mid-battle) has no
/// place to go back to, so it just breaks.
/// </summary>
public class PieceReform : MonoBehaviour
{
    // Seconds the fragments lie where they fell before heading back.
    private const float Delay = 1.2f;

    // Seconds each fragment takes to fly back.
    private const float Duration = 1f;

    // The most a fragment waits behind the first one, so they don't all
    // arrive at once.
    private const float Stagger = 0.35f;

    // How high the fragments arc on their way back, in world units.
    private const float ArcHeight = 1.5f;

    private PawnHolder home;

    public PawnHolder Home => home;

    // The fallen pieces rebuilt (or rebuilding) in the case, for the battle
    // rewards. Ones from earlier scenes are destroyed, so null.
    public static readonly List<(int deckIndex, PawnHolder home, GameObject whole)> Fallen = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Fallen.Clear();
    }

    public static void Forget(GameObject whole)
    {
        Fallen.RemoveAll(fallen => fallen.whole == null || fallen.whole == whole);
    }

    // Stand-ins for the piece: whole, and one per fragment.
    private GameObject whole;
    private readonly List<Shard> shards = new();

    // From where the piece was when it broke to where it's rebuilt.
    private Vector3 toHome;

    private class Shard
    {
        public Transform Source;
        public Transform Copy;
        public Vector3 EndPosition;
        public Quaternion EndRotation;
    }

    public void SetHome(PawnHolder holder)
    {
        home = holder;
    }

    // Called just before the piece breaks, while it's still whole.
    public void BeforeBreak(int deckIndex)
    {
        // Outside a run (no deck index) there are no lives to run out of.
        if (home == null || (deckIndex >= 0 && !RunDeck.IsAlive(deckIndex)) ||
            !PiecePivotUtility.TryGetBaseOffset(transform, out Vector3 baseOffset))
        {
            return;
        }

        toHome = home.StandingPoint - (transform.position - baseOffset);
        whole = new GameObject($"{name} (Reformed)");
        Fallen.RemoveAll(fallen => fallen.whole == null);
        Fallen.Add((deckIndex, home, whole));

        foreach (MeshRenderer source in GetComponentsInChildren<MeshRenderer>())
        {
            // Not its fire: a fallen piece has no turn coming.
            if (!source.enabled || source.GetComponentInParent<LowPolyFire>() != null)
            {
                continue;
            }

            Transform copy = CopyMesh(source);

            if (copy != null)
            {
                copy.position += toHome;
                copy.SetParent(whole.transform, true);
            }
        }

        whole.SetActive(false);
    }

    // Called straight after, while the fragments haven't moved yet: where
    // each one is now is where it belongs in the rebuilt piece.
    public void AfterBreak()
    {
        if (whole == null)
        {
            return;
        }

        if (TryGetComponent(out RayfireRigid rigid) && rigid.HasFragments)
        {
            foreach (RayfireRigid fragment in rigid.fragments)
            {
                if (fragment == null || !fragment.TryGetComponent(out MeshRenderer source))
                {
                    continue;
                }

                Transform copy = CopyMesh(source);

                if (copy == null)
                {
                    continue;
                }

                copy.gameObject.SetActive(false);

                // So they go too if the rebuilt piece is replaced early.
                copy.SetParent(whole.transform, true);

                shards.Add(new Shard
                {
                    Source = fragment.transform,
                    Copy = copy,
                    EndPosition = copy.position + toHome,
                    EndRotation = copy.rotation
                });
            }
        }

        // Run by the stand-in's own object, since the piece gets switched off.
        whole.AddComponent<Runner>().Run(Reassemble(whole, shards));
    }

    private static IEnumerator Reassemble(GameObject whole, List<Shard> shards)
    {
        // The stand-in starts out active, only hidden, so it can run this.
        yield return new WaitForSeconds(Delay);

        List<Vector3> starts = new();
        List<Quaternion> startRotations = new();
        List<float> waits = new();

        // The copies take over from the real fragments, where those lie now.
        foreach (Shard shard in shards)
        {
            if (shard.Source != null && shard.Source.gameObject.activeInHierarchy)
            {
                shard.Copy.SetPositionAndRotation(shard.Source.position, shard.Source.rotation);
                shard.Source.gameObject.SetActive(false);
            }
            else
            {
                shard.Copy.position = shard.EndPosition - Vector3.up;
            }

            shard.Copy.gameObject.SetActive(true);
            starts.Add(shard.Copy.position);
            startRotations.Add(shard.Copy.rotation);
            waits.Add(Random.Range(0f, Stagger));
        }

        for (float time = 0f; shards.Count > 0 && time < Duration + Stagger; time += Time.deltaTime)
        {
            for (int i = 0; i < shards.Count; i++)
            {
                float k = Mathf.SmoothStep(0f, 1f, (time - waits[i]) / Duration);
                Vector3 arc = Vector3.up * (ArcHeight * Mathf.Sin(k * Mathf.PI));

                shards[i].Copy.SetPositionAndRotation(
                    Vector3.Lerp(starts[i], shards[i].EndPosition, k) + arc,
                    Quaternion.Slerp(startRotations[i], shards[i].EndRotation, k));
            }

            yield return null;
        }

        foreach (Shard shard in shards)
        {
            Destroy(shard.Copy.gameObject);
        }

        foreach (Transform part in whole.transform)
        {
            part.gameObject.SetActive(true);
        }
    }

    // A copy of just what's drawn, where it's drawn - nothing that moves,
    // collides or counts as a piece.
    private static Transform CopyMesh(MeshRenderer source)
    {
        if (!source.TryGetComponent(out MeshFilter filter) || filter.sharedMesh == null)
        {
            return null;
        }

        GameObject copy = new(source.name) { layer = source.gameObject.layer };
        copy.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
        copy.transform.localScale = source.transform.lossyScale;
        copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        copy.AddComponent<MeshRenderer>().sharedMaterials = source.sharedMaterials;
        return copy.transform;
    }

    private class Runner : MonoBehaviour
    {
        public void Run(IEnumerator routine)
        {
            // Hidden until the fragments are back together.
            foreach (Transform part in transform)
            {
                part.gameObject.SetActive(false);
            }

            gameObject.SetActive(true);
            StartCoroutine(routine);
        }
    }
}
