#if UNITY_EDITOR
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Splines;
using UnityEditor;
using System;
using System.Collections;
using System.Collections.Generic;

[ExecuteAlways]
[RequireComponent(typeof(SplineContainer))]
public class SplineInstantiateOrdered : MonoBehaviour
{
	public enum AlignmentMode
	{
		None,
		SplineXY,
		SplineXYZ,
		LayerMask,
	}

	public Action<bool> OnSplineChanged;

	[HideInInspector] public SplineContainer splineContainer;
	[SerializeField] public List<SplineInstance> splineInstances = new List<SplineInstance>();

	[Header("Parameters\n")]
	[Tooltip("Have new instances use this object by default.")]
	[SerializeField] protected GameObject defaultInstance;

	[Tooltip("Distance between prefab instances.\n\nMinimum value can be lowered at your own peril.")]
	[Min(3f)][SerializeField] protected float distanceBetween = 10f;

	[Tooltip("If true, separates instances by the specified distance between. Otherwise instances will be spaced evenly along the spline.")]
	[SerializeField] protected bool fixedDistance = false;

	[Tooltip("If true, snaps the last instance to the end point of the spline, even if fixed distance is true.")]
	[SerializeField] protected bool forceLastToKnot = false;

	[Tooltip("Snaps all instances to surfaces using the target LayerMask, regardless of instances' Snap to LayerMask state.")]
	[SerializeField] protected bool snapAllToLayerMask = false;

	[Tooltip("Layer to snap instances to.")]
	[SerializeField] private LayerMask targetLayerMask = 0;

	[Tooltip("Alignment modes:\n\n* None: align to spline tangent only.\n* SplineXY: align to spline forward and up.\n* SplineXYZ: align to all spline axes.\n* LayerMask: align to surfaces using LayerMask.\n\nOnly affects instances with alignment mode set to None.")]
	[SerializeField] protected AlignmentMode alignmentMode = AlignmentMode.None;

	[Header("Debug\n")]
	[SerializeField] protected bool debugRays = false;

	private float splineDistance;
	private int instancesBetwen;
	private int currentInstances;

	private void OnEnable()
	{
		if (Application.isPlaying)
		{
			return;
		}
		splineContainer = GetComponent<SplineContainer>();

		BezierKnot[] knots = splineContainer.Spline.ToArray();

		if (knots.Length == 0)
		{
			for (int i = knots.Length; i < 2; i++)
			{
				splineContainer.Spline.Add(new BezierKnot(new Vector3(0f, 0f, i)));
			}
			return;
		}

		if (splineInstances.Count == 0)
		{
			for (int i = 0; i < 2; i++) // add base start and end points
			{
				splineInstances.Add(new SplineInstance
				{
					Position = knots[i].Position,
				});
			}
		}
	}

	private void Update()
	{
		if (Application.isPlaying || splineContainer == null || splineInstances == null)
		{
			return;
		}
		BezierKnot[] knots = splineContainer.Spline.ToArray();

		if (knots.Length < 2)
		{
			for (int i = knots.Length; i < 2; i++)
			{
				splineContainer.Spline.Add(new BezierKnot(new Vector3(0f, 0f, i)));
			}
			return;
		}
		splineDistance = splineContainer.CalculateLength();
		instancesBetwen = Mathf.Max(0, Mathf.FloorToInt(splineDistance / distanceBetween) - 1); // in case only on instance is present
		currentInstances = Mathf.Max(0, splineInstances.Count - 2); // minus start and end points

		float evenDistance = splineDistance / Mathf.Max(1, splineInstances.Count - 1);

		// check for instance count change
		if (instancesBetwen < currentInstances) // spline srhunk
		{
			for (int i = currentInstances; i > instancesBetwen; i--) // removes from the second to last instance to the index/amount of in-between prefabs to instantiate
			{
				if (splineInstances[i].Instance != null && splineInstances[i].Instance.transform.IsChildOf(transform))
				{
					DestroyImmediate(splineInstances[i].Instance);
				}
				splineInstances.RemoveAt(i);
			}
			EditorUtility.SetDirty(this);
			StartCoroutine(OnSplineChangedInvoke());
			return;
		}
		else if (instancesBetwen > currentInstances) // spline grew
		{
			for (int i = currentInstances + 1; i <= instancesBetwen; i++)
			{
				Vector3 targetPosition;
				float t;

				if (fixedDistance) // instance using fixed spacing
				{
					t = distanceBetween * i / splineDistance;
				}
				else // instance using even spacing
				{
					t = evenDistance * i / splineDistance;
				}
				targetPosition = splineContainer.Spline.EvaluatePosition(t);

				GameObject targetPrefab = null;

				if (defaultInstance != null)
				{
					if(PrefabUtility.GetPrefabInstanceStatus(defaultInstance) == PrefabInstanceStatus.Connected) // ensure prefab points to the actual prefab asset instead of a scene reference
					{
						GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(defaultInstance);
						defaultInstance = sourcePrefab;
						targetPrefab = PrefabUtility.InstantiatePrefab(defaultInstance, transform) as GameObject;
					}
					else
					{
						targetPrefab = PrefabUtility.InstantiatePrefab(defaultInstance, transform) as GameObject;
					}
				}
				
				splineInstances.Insert(i, new SplineInstance
				{
					Prefab = defaultInstance,
					Instance = targetPrefab,
					Position = targetPosition,
					PositionOffset = Vector3.zero, // could use targetPrefab.transform.position to use original prefab's position
					RotationOffset = targetPrefab != null ? targetPrefab.transform.rotation.eulerAngles : Vector3.zero,
					Scale = targetPrefab != null ? targetPrefab.transform.localScale : Vector3.one,
				});
				EditorUtility.SetDirty(this);
				StartCoroutine(OnSplineChangedInvoke());
			}
			return;
		}
		else // check if prefabs and instances are valid
		{
			for (int j = 0; j < splineInstances.Count; j++)
			{
				if (splineInstances[j].Prefab != null && splineInstances[j].Instance == null) // instantiate set prefab in case it was removed by other means
				{
					if (PrefabUtility.GetPrefabInstanceStatus(splineInstances[j].Prefab) == PrefabInstanceStatus.Connected) // ensure prefab points to the actual prefab asset instead of a scene reference
					{
						GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(splineInstances[j].Prefab);
						splineInstances[j].Prefab = sourcePrefab;
					}
					GameObject targetPrefab = PrefabUtility.InstantiatePrefab(splineInstances[j].Prefab, transform) as GameObject;

					splineInstances[j].Instance = targetPrefab;
					splineInstances[j].PositionOffset = Vector3.zero; // could use targetPrefab.transform.position to use original prefab's position
					splineInstances[j].RotationOffset = targetPrefab != null ? targetPrefab.transform.rotation.eulerAngles : Vector3.zero;
					splineInstances[j].Scale = targetPrefab != null ? targetPrefab.transform.localScale : Vector3.one;

					EditorUtility.SetDirty(this);
					StartCoroutine(OnSplineChangedInvoke());
					return;
				}
				else if (splineInstances[j].Prefab == null && splineInstances[j].Instance != null) // remove instance if prefab is missing or desired prefab doesn't match the instanced one
				{
					DestroyImmediate(splineInstances[j].Instance);
					splineInstances[j].Instance = null;
					EditorUtility.SetDirty(this);
					StartCoroutine(OnSplineChangedInvoke());
				}
				else if (splineInstances[j].Prefab != null && splineInstances[j].Instance != null && splineInstances[j].Prefab.name != splineInstances[j].Instance.name) // reset instance if it doesn't match with its set prefab
				{
					splineInstances[j].Instance = null;
					EditorUtility.SetDirty(this);
					StartCoroutine(OnSplineChangedInvoke());
				}
				else if (splineInstances[j].Prefab == null | splineInstances[j].Instance == null) // in case references go missing for some reason
				{
					splineInstances[j].Prefab = null;
					splineInstances[j].Instance = null;
				}

				if (splineInstances[j].Prefab == null && defaultInstance != null) // reset prefab to default prefab
				{
					if(PrefabUtility.GetPrefabInstanceStatus(defaultInstance) == PrefabInstanceStatus.Connected) // ensure prefab points to the actual prefab asset instead of a scene reference
					{
						GameObject sourcePrefab = PrefabUtility.GetCorrespondingObjectFromSource(defaultInstance);
						defaultInstance = sourcePrefab;
					}
					splineInstances[j].Prefab = defaultInstance;
				}
			}
		}

		// update instance transforms
		for (int i = 0; i < splineInstances.Count; i++)
		{
			Vector3 targetPosition;
			float t;

			if (splineInstances[i].Instance != null)
			{
				if (splineInstances.Count > 1 && i == splineInstances.Count - 1 && forceLastToKnot) // force last instance to spline end point
				{
					t = 1f;
				}
				else if (fixedDistance) // instance using fixed spacing
				{
					t = distanceBetween * i > 0 ? (distanceBetween * i / splineDistance) : 0;
				}
				else // instance using even spacing
				{
					t = evenDistance * i > 0 ? (evenDistance * i / splineDistance) : 0;
				}
				targetPosition = splineContainer.Spline.EvaluatePosition(t);

				splineInstances[i].Instance.transform.localPosition = targetPosition; // local position along spline

				bool rayHit = Physics.Raycast(splineInstances[i].Instance.transform.position + new Vector3(0f, 1024f, 0f), Vector3.down, out RaycastHit hit, Mathf.Infinity, targetLayerMask);

				if (rayHit && (snapAllToLayerMask || splineInstances[i].SnapToLayerMask)) // reposition at hit surface
				{
					splineInstances[i].Instance.transform.position = hit.point;
				}
				Quaternion selectedRotation;
				float3 tangent;

				if (t >= 1f) // evaluate direction just before the end point
				{
					tangent = splineContainer.Spline.EvaluateTangent(1f - 0.001f);
				}
				else
				{
					tangent = splineContainer.Spline.EvaluateTangent(t);
				}

				if (math.lengthsq(tangent) < 0.001f)
				{
					splineInstances[i].Instance.transform.rotation = Quaternion.Euler(splineInstances[i].RotationOffset);
					continue;
				}
				tangent = math.normalize(tangent);

				Vector3 tangentVector = (Vector3)tangent;
				Quaternion splineDirection = Quaternion.LookRotation(tangentVector, Vector3.up);
				Vector3 splineEuler = splineDirection.eulerAngles;

				AlignmentMode mode = splineInstances[i].AlignmentMode != AlignmentMode.None ? splineInstances[i].AlignmentMode : alignmentMode; // set global alignment mode if instance has no alignment set, otherwise set to instance's own alignment mode

				switch (mode)
				{
					case AlignmentMode.LayerMask:
					{
						Vector3 up = rayHit ? hit.normal : Vector3.up;
						Vector3 planeForward = Vector3.ProjectOnPlane(tangentVector, up).normalized; // project tangent onto hit normal

						if (planeForward.sqrMagnitude < 0.001f)
						{
							planeForward = tangentVector; // fallback if tangent is parallel to normal
						}
						selectedRotation = Quaternion.LookRotation(planeForward, up);
						break;
					}
					case AlignmentMode.SplineXYZ:
					{
						selectedRotation = Quaternion.LookRotation(tangentVector, Vector3.up);
						break;
					}
					case AlignmentMode.SplineXY: // no roll
					{
						selectedRotation = Quaternion.Euler(splineEuler.x, splineEuler.y, 0f);
						break;
					}
					default: // no pitch or roll
					{
						selectedRotation = Quaternion.Euler(0f, splineEuler.y, 0f);
						break;
					}
				}

				if (debugRays)
				{
					Debug.DrawRay(splineInstances[i].Position, tangentVector * 3f, Color.red);
					Debug.DrawRay(splineInstances[i].Position, selectedRotation * Vector3.up * 3f, Color.green);
					Debug.DrawRay(splineInstances[i].Position, selectedRotation * Vector3.right * 3f, Color.magenta);
				}
				Quaternion finalRotation = selectedRotation * Quaternion.Euler(splineInstances[i].RotationOffset); // apply custom rotation

				splineInstances[i].Instance.transform.localRotation = finalRotation;
				splineInstances[i].Instance.transform.position += splineInstances[i].PositionOffset;
				splineInstances[i].Position = splineInstances[i].Instance.transform.position;
				splineInstances[i].Instance.transform.localScale = splineInstances[i].Scale;
			}
		}
	}


	private IEnumerator OnSplineChangedInvoke() // for notifying dependents, if any
	{
		yield return new WaitForEndOfFrame();
		OnSplineChanged?.Invoke(true);
	}
}

[Serializable]
public class SplineInstance
{
	public GameObject Prefab;
	[HideInInspector] public GameObject Instance;
	[HideInInspector] public Vector3 Position;
	public Vector3 PositionOffset;
	public Vector3 RotationOffset;
	public Vector3 Scale;
	public bool SnapToLayerMask;
	public SplineInstantiateOrdered.AlignmentMode AlignmentMode;

	public SplineInstance(GameObject prefab = null, GameObject instance = null, Vector3 pos = new Vector3(), Vector3 posOffset = new Vector3(), Vector3 rotOffset = new Vector3(), Vector3 scale = new Vector3(), bool snapToLayerMask = false, SplineInstantiateOrdered.AlignmentMode alignmentMode = SplineInstantiateOrdered.AlignmentMode.None)
	{
		Prefab = prefab;
		Instance = instance;
		Position = pos;
		PositionOffset = posOffset;
		RotationOffset = rotOffset;
		Scale = scale == Vector3.zero ? Vector3.one : scale;
		SnapToLayerMask = snapToLayerMask;
		AlignmentMode = alignmentMode;
	}
}
#endif
