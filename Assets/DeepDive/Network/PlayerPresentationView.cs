using System.Collections.Generic;
using DeepDive.Core.Contracts;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeepDive.Network
{
    [DisallowMultipleComponent]
    public sealed class PlayerPresentationView : MonoBehaviour
    {
        [Header("Optional explicit P3.1 bindings")]
        [SerializeField] private Animator animator;
        [SerializeField] private Renderer[] firstPersonRenderers;
        [SerializeField] private Renderer[] thirdPersonRenderers;
        [SerializeField] private GameObject firstPersonHarpoon;
        [SerializeField] private GameObject firstPersonCamera;
        [SerializeField] private GameObject firstPersonCameraAdvanced;
        [SerializeField] private GameObject firstPersonCameraProfessional;
        [SerializeField] private GameObject thirdPersonHarpoon;
        [SerializeField] private GameObject thirdPersonCamera;
        [SerializeField] private GameObject thirdPersonCameraAdvanced;
        [SerializeField] private GameObject thirdPersonCameraProfessional;

        [Header("P3.1 runtime presentation")]
        [SerializeField] private DiverPresentationCatalog presentationCatalog;
        [SerializeField] private Transform firstPersonMount;
        [SerializeField] private Transform thirdPersonMount;
        [SerializeField] private bool buildFirstPersonArms = true;

        private readonly HashSet<int> parameters = new HashSet<int>();
        private Renderer fallbackBody;
        private GameObject runtimeRig;
        private GameObject runtimeFirstPersonArms;
        private GameObject headCameraProp;
        private Renderer headCameraRecIndicator;
        private bool initialized;
        private int drivenAnimatorState;
        private CoastalDiverPose bodyPose, armsPose;
        private NetworkPlayer networkPlayer;
        private readonly EquipmentVisualTransition equipmentTransition=new EquipmentVisualTransition();
        private readonly Dictionary<Transform,Pose> ownerEquipmentRest=new Dictionary<Transform,Pose>();
        public HeldEquipmentMode DisplayedEquipment=>equipmentTransition.Displayed;
        public float EquipmentLowering=>equipmentTransition.Lowering;
        public bool IsChangingEquipment=>equipmentTransition.IsSwitching;
        public Transform ActionBodyFrame { get { EnsureInitialized();return bodyPose!=null ? bodyPose.Model : null; } }
        public Transform ActionHip { get { EnsureInitialized();return bodyPose!=null ? bodyPose.Hip : null; } }
        public float ActionGripError(bool firstPerson,Vector3 left,Vector3 right)
        {
            var pose=firstPerson?armsPose:bodyPose;
            return pose==null?float.PositiveInfinity:Mathf.Max(Vector3.Distance(pose.RepairLeftPalmPosition,left),Vector3.Distance(pose.RepairRightPalmPosition,right));
        }
        public void ApplyActionGrips(Vector3 left,Vector3 right,Quaternion leftRotation,Quaternion rightRotation)
        {
            ApplyRepairGrips(left,right,leftRotation,rightRotation,true);
            // World props and both rigs share the actual posed shoulders, including the swim pitch.
            if(networkPlayer!=null && networkPlayer.IsOwner && armsPose!=null && bodyPose!=null && bodyPose.Model!=null && armsPose.Model!=null)
            {
                armsPose.Model.SetPositionAndRotation(bodyPose.Model.position,bodyPose.Model.rotation);
                armsPose.PresentRepair(left,right,leftRotation,rightRotation,true);
            }
        }

        // Cosmetic IK follows the visible grip markers after the ordinary locomotion pose.
        // These targets never move the player root or submit gameplay actions.
        public void ApplyRepairGrips(Vector3 left,Vector3 right,Quaternion leftRotation,Quaternion rightRotation,bool finishStroke=false,bool gripLeft=true)
        {
            EnsureInitialized();
            // World-space contact must use the body's shoulder frame. Keeping the
            // usual camera-relative arms while looking down moves shoulders forward
            // and makes a reachable world grip unreachable in first person.
            if(runtimeFirstPersonArms!=null)
                runtimeFirstPersonArms.transform.SetPositionAndRotation(transform.position+Vector3.up*
                    (networkPlayer!=null ? networkPlayer.VisualBoatSeated ? NetworkPlayer.BoatSeatedVisualOffset : networkPlayer.WaterViewLift : 0),transform.rotation);
            // The accepted final stroke clears transient work before the short visual
            // recovery ends. Keep its hands, and hide ordinary equipment during recovery.
            if(finishStroke && networkPlayer!=null && networkPlayer.IsOwner)
                SetRendererGroup(firstPersonRenderers,true,false);
            SetActive(firstPersonHarpoon,false);SetActive(thirdPersonHarpoon,false);HideAllCameras();
            bodyPose?.PresentRepair(left,right,leftRotation,rightRotation,gripLeft);
            if (networkPlayer != null && networkPlayer.IsOwner)
                armsPose?.PresentRepair(left,right,leftRotation,rightRotation,gripLeft);
        }

        private static readonly int LocomotionParam = Animator.StringToHash("LocomotionMode");
        private static readonly int SpeedParam = Animator.StringToHash("MoveSpeed");
        private static readonly int EquipmentParam = Animator.StringToHash("HeldEquipment");
        private static readonly int RecordingParam = Animator.StringToHash("Recording");

        public void BindFallback(Renderer renderer)
        {
            fallbackBody = renderer;
            EnsureInitialized();
        }

        public void Apply(bool isOwner, PlayerPresentationState state, float normalizedSpeed)
        {
            EnsureInitialized();
            var cameraTier = networkPlayer != null ? networkPlayer.CurrentCameraTier : CameraTier.Basic;
            Apply(isOwner, state, normalizedSpeed, cameraTier);
        }

        public void Apply(bool isOwner, PlayerPresentationState state, float normalizedSpeed, CameraTier cameraTier)
        {
            EnsureInitialized();
            equipmentTransition.Tick(state.HeldEquipment,cameraTier,Time.unscaledDeltaTime,
                state.Recording || state.Locomotion==LocomotionMode.Passive || state.Locomotion==LocomotionMode.Seated);
            var headMounted = networkPlayer != null && networkPlayer.RecordingHeadMounted.Value;
            var handRecording = PlayerPresentationRules.UsesHandRecordingPose(state, headMounted);
            var visualState=new PlayerPresentationState(state.Locomotion,equipmentTransition.Displayed,handRecording);
            cameraTier=equipmentTransition.Tier;
            var lowered=equipmentTransition.Lowering;
            foreach(var rest in ownerEquipmentRest)
            {
                if(rest.Key==null)continue;
                rest.Key.localPosition=rest.Value.position+new Vector3(0,-.34f*lowered,-.10f*lowered);
                rest.Key.localRotation=Quaternion.Euler(25*lowered,0,-7*lowered)*rest.Value.rotation;
            }
            if(runtimeFirstPersonArms!=null)
            {
                runtimeFirstPersonArms.transform.localPosition=new Vector3(0,-1.65f,0);
                runtimeFirstPersonArms.transform.localRotation=Quaternion.identity;
            }

            var showEquipment = state.Locomotion != LocomotionMode.Passive;
            SetRendererGroup(firstPersonRenderers, isOwner && showEquipment && visualState.HeldEquipment != HeldEquipmentMode.None, false);
            SetRendererGroup(thirdPersonRenderers, true, isOwner);

            var hasHumanRig = thirdPersonRenderers != null && thirdPersonRenderers.Length > 0;
            if (fallbackBody != null)
            {
                fallbackBody.enabled = !hasHumanRig;
                if (fallbackBody.enabled)
                    fallbackBody.shadowCastingMode = isOwner ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }

            SetActive(firstPersonHarpoon, isOwner && showEquipment && visualState.HeldEquipment == HeldEquipmentMode.Harpoon);
            SetActive(thirdPersonHarpoon, !isOwner && showEquipment && visualState.HeldEquipment == HeldEquipmentMode.Harpoon);

            var showCamera = showEquipment && visualState.HeldEquipment == HeldEquipmentMode.Camera;
            SetCameraTier(firstPersonCamera, firstPersonCameraAdvanced, firstPersonCameraProfessional,
                isOwner && showCamera, cameraTier);
            SetCameraTier(thirdPersonCamera, thirdPersonCameraAdvanced, thirdPersonCameraProfessional,
                !isOwner && showCamera, cameraTier);

            UpdateHeadCameraProp(isOwner, showEquipment);
            ApplyAnimator(new PlayerPresentationState(state.Locomotion, state.HeldEquipment, handRecording), normalizedSpeed);
            var airPhase = networkPlayer != null ? (LandAirPhase)networkPlayer.LandAirPresentation.Value : LandAirPhase.Grounded;
            bodyPose?.Present(visualState, normalizedSpeed,lowered,networkPlayer!=null?networkPlayer.WaterViewLift:0,
                networkPlayer!=null && networkPlayer.VisualBoatSeated, airPhase);
            armsPose?.Present(visualState, normalizedSpeed,lowered);
        }

        private void UpdateHeadCameraProp(bool isOwner, bool showEquipment)
        {
            var visible = !isOwner && showEquipment && networkPlayer != null &&
                networkPlayer.HeadCameraOwned.Value;
            if (visible && headCameraProp == null)
            {
                var head = animator != null && animator.isHuman
                    ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
                if (head == null && runtimeRig != null)
                    head = FindDescendant(runtimeRig.transform, "Head");
                // If a rig has no head attachment, don't invent a floating camera.
                if (head == null) return;
                headCameraProp = new GameObject("HeadCameraAttachment");
                headCameraProp.transform.SetParent(head, false);
                headCameraProp.transform.localPosition = new Vector3(0f, .13f, .13f);
                HeadCameraPart("Body", Vector3.zero, new Vector3(.10f, .065f, .055f), PrimitiveType.Cube, out _);
                HeadCameraPart("Lens", new Vector3(0f, 0f, .039f),
                    new Vector3(.034f, .034f, .022f), PrimitiveType.Sphere, out _);
                HeadCameraPart("REC", new Vector3(.038f, .025f, .031f),
                    Vector3.one * .012f, PrimitiveType.Sphere, out headCameraRecIndicator);
            }
            SetActive(headCameraProp, visible);
            if (headCameraRecIndicator != null)
                headCameraRecIndicator.enabled = visible && networkPlayer.RecordingHeadMounted.Value &&
                    networkPlayer.RecordingPresentation.Value;
        }

        private void HeadCameraPart(string partName, Vector3 position, Vector3 scale,
            PrimitiveType type, out Renderer partRenderer)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = partName;
            part.transform.SetParent(headCameraProp.transform, false);
            part.transform.localPosition = position;
            part.transform.localScale = scale;
            var collider = part.GetComponent<Collider>();
            if (collider != null) collider.enabled = false;
            partRenderer = part.GetComponent<Renderer>();
        }

        private void EnsureInitialized()
        {
            if (initialized) return;
            initialized = true;
            networkPlayer = GetComponent<NetworkPlayer>();

            if (presentationCatalog == null)
                presentationCatalog = Resources.Load<DiverPresentationCatalog>(DiverPresentationCatalog.ResourceName);

            if (thirdPersonMount == null) thirdPersonMount = transform;
            if (firstPersonMount == null)
            {
                var ownerCamera = GetComponentInChildren<Camera>(true);
                if (ownerCamera != null) firstPersonMount = ownerCamera.transform;
            }

            BuildRuntimePresentation();
            foreach(var prop in new[]{firstPersonHarpoon,firstPersonCamera,firstPersonCameraAdvanced,firstPersonCameraProfessional})
                if(prop!=null)ownerEquipmentRest[prop.transform]=new Pose(prop.transform.localPosition,prop.transform.localRotation);

            if (animator == null) animator = GetComponentInChildren<Animator>(true);
            if (animator != null)
            {
                foreach (var parameter in animator.parameters)
                    parameters.Add(parameter.nameHash);
            }

            SetRendererGroup(firstPersonRenderers, false, false);
            SetActive(firstPersonHarpoon, false);
            SetActive(thirdPersonHarpoon, false);
            HideAllCameras();
        }

        private void BuildRuntimePresentation()
        {
            if (presentationCatalog == null) return;

            if (runtimeRig == null && presentationCatalog.ThirdPersonRigPrefab != null)
            {
                runtimeRig = Instantiate(presentationCatalog.ThirdPersonRigPrefab, thirdPersonMount, false);
                runtimeRig.name = "P3_ThirdPersonDiverRig";
                runtimeRig.transform.localPosition = Vector3.zero;
                runtimeRig.transform.localRotation = Quaternion.identity;
                runtimeRig.transform.localScale = Vector3.one;
                bodyPose = runtimeRig.GetComponent<CoastalDiverPose>();

                if (animator == null) animator = runtimeRig.GetComponentInChildren<Animator>(true);
                if (thirdPersonRenderers == null || thirdPersonRenderers.Length == 0)
                    thirdPersonRenderers = runtimeRig.GetComponentsInChildren<Renderer>(true);

                var handSocket = FindDescendant(runtimeRig.transform, "Socket_RightHand_Equipment");
                if (handSocket != null)
                {
                    if (thirdPersonHarpoon == null)
                        thirdPersonHarpoon = InstantiateGripAligned(presentationCatalog.HarpoonPropPrefab, handSocket,
                            "P3_ThirdPersonHarpoon");
                    if (thirdPersonCamera == null)
                        thirdPersonCamera = InstantiateGripAligned(presentationCatalog.CameraPropPrefab, handSocket,
                            "P3_ThirdPersonCamera");
                    if (thirdPersonCameraAdvanced == null && presentationCatalog.CameraAdvancedPropPrefab != null)
                        thirdPersonCameraAdvanced = InstantiateGripAligned(presentationCatalog.CameraAdvancedPropPrefab, handSocket,
                            "P4_ThirdPersonCameraAdvanced");
                    if (thirdPersonCameraProfessional == null && presentationCatalog.CameraProfessionalPropPrefab != null)
                        thirdPersonCameraProfessional = InstantiateGripAligned(presentationCatalog.CameraProfessionalPropPrefab, handSocket,
                            "P4_ThirdPersonCameraProfessional");
                }
            }

            if (firstPersonMount == null) return;

            if (buildFirstPersonArms && (firstPersonRenderers == null || firstPersonRenderers.Length == 0))
            {
                if (presentationCatalog.FirstPersonArmsPrefab != null)
                {
                    runtimeFirstPersonArms = Instantiate(presentationCatalog.FirstPersonArmsPrefab, firstPersonMount, false);
                    runtimeFirstPersonArms.transform.localPosition = new Vector3(0, -1.65f, 0);
                    armsPose = runtimeFirstPersonArms.GetComponent<CoastalDiverPose>();
                    firstPersonRenderers = runtimeFirstPersonArms.GetComponentsInChildren<Renderer>(true);
                }
                else firstPersonRenderers = BuildFirstPersonArms(firstPersonMount);
            }

            if (firstPersonHarpoon == null && presentationCatalog.HarpoonPropPrefab != null)
            {
                firstPersonHarpoon = Instantiate(presentationCatalog.HarpoonPropPrefab, firstPersonMount, false);
                firstPersonHarpoon.name = "P3_FirstPersonHarpoon";
                firstPersonHarpoon.transform.localPosition = new Vector3(0.27f, -0.28f, 0.55f);
                firstPersonHarpoon.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            }

            if (firstPersonCamera == null && presentationCatalog.CameraPropPrefab != null)
                firstPersonCamera = InstantiateFirstPersonCamera(presentationCatalog.CameraPropPrefab, "P3_FirstPersonCamera");
            if (firstPersonCameraAdvanced == null && presentationCatalog.CameraAdvancedPropPrefab != null)
                firstPersonCameraAdvanced = InstantiateFirstPersonCamera(presentationCatalog.CameraAdvancedPropPrefab,
                    "P4_FirstPersonCameraAdvanced");
            if (firstPersonCameraProfessional == null && presentationCatalog.CameraProfessionalPropPrefab != null)
                firstPersonCameraProfessional = InstantiateFirstPersonCamera(presentationCatalog.CameraProfessionalPropPrefab,
                    "P4_FirstPersonCameraProfessional");
        }

        private GameObject InstantiateFirstPersonCamera(GameObject prefab, string instanceName)
        {
            if (prefab == null || firstPersonMount == null) return null;
            var instance = Instantiate(prefab, firstPersonMount, false);
            instance.name = instanceName;
            instance.transform.localPosition = new Vector3(0f, -0.16f, 0.42f);
            instance.transform.localRotation = Quaternion.identity;
            return instance;
        }

        private void ApplyAnimator(PlayerPresentationState state, float normalizedSpeed)
        {
            if (animator == null) return;

            normalizedSpeed = Mathf.Clamp01(normalizedSpeed);
            var hasSpeedParameter = parameters.Contains(SpeedParam);

            if (hasSpeedParameter)
            {
                if (parameters.Contains(LocomotionParam)) animator.SetInteger(LocomotionParam, (int)state.Locomotion);
                animator.SetFloat(SpeedParam, normalizedSpeed);
            }
            else
            {
                // Mert's first controller revision only had LocomotionMode and used same-value
                // transitions for idle/walk and surface/tread. Put that parameter outside the
                // transition range and drive the named state directly so it cannot ping-pong.
                if (parameters.Contains(LocomotionParam)) animator.SetInteger(LocomotionParam, 99);
                var stateName = PlayerPresentationRules.ResolveAnimatorStateName(state.Locomotion, normalizedSpeed);
                var stateHash = Animator.StringToHash("Base Layer." + stateName);
                if (stateHash != drivenAnimatorState && animator.HasState(0, stateHash))
                {
                    drivenAnimatorState = stateHash;
                    animator.CrossFade(stateHash, 0.12f, 0);
                }
            }

            if (parameters.Contains(EquipmentParam)) animator.SetInteger(EquipmentParam, (int)state.HeldEquipment);
            if (parameters.Contains(RecordingParam)) animator.SetBool(RecordingParam, state.Recording);
        }

        private Renderer[] BuildFirstPersonArms(Transform mount)
        {
            runtimeFirstPersonArms = new GameObject("P3_FirstPersonArms");
            runtimeFirstPersonArms.transform.SetParent(mount, false);

            CreatePrimitivePart(runtimeFirstPersonArms.transform, PrimitiveType.Capsule, "RightForearm",
                new Vector3(0.22f, -0.24f, 0.40f), Quaternion.Euler(72f, 0f, -12f),
                new Vector3(0.055f, 0.20f, 0.055f));
            CreatePrimitivePart(runtimeFirstPersonArms.transform, PrimitiveType.Sphere, "RightHand",
                new Vector3(0.24f, -0.20f, 0.62f), Quaternion.identity, new Vector3(0.09f, 0.09f, 0.11f));
            CreatePrimitivePart(runtimeFirstPersonArms.transform, PrimitiveType.Capsule, "LeftForearm",
                new Vector3(-0.22f, -0.24f, 0.40f), Quaternion.Euler(72f, 0f, 12f),
                new Vector3(0.055f, 0.20f, 0.055f));
            CreatePrimitivePart(runtimeFirstPersonArms.transform, PrimitiveType.Sphere, "LeftHand",
                new Vector3(-0.24f, -0.20f, 0.62f), Quaternion.identity, new Vector3(0.09f, 0.09f, 0.11f));

            return runtimeFirstPersonArms.GetComponentsInChildren<Renderer>(true);
        }

        private static void CreatePrimitivePart(Transform parent, PrimitiveType type, string name,
            Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
        {
            var part = GameObject.CreatePrimitive(type);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = localPosition;
            part.transform.localRotation = localRotation;
            part.transform.localScale = localScale;

            var collider = part.GetComponent<Collider>();
            if (collider == null) return;
            if (Application.isPlaying) Destroy(collider);
            else DestroyImmediate(collider);
        }

        private static GameObject InstantiateGripAligned(GameObject prefab, Transform mount, string instanceName)
        {
            if (prefab == null || mount == null) return null;
            var instance = Instantiate(prefab, mount, false);
            instance.name = instanceName;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;

            var grip = FindDescendant(instance.transform, "GripPoint");
            if (grip != null && grip.parent == instance.transform)
            {
                instance.transform.localRotation = Quaternion.Inverse(grip.localRotation);
                instance.transform.localPosition = -(instance.transform.localRotation * grip.localPosition);
            }
            return instance;
        }

        private static Transform FindDescendant(Transform root, string name)
        {
            if (root == null) return null;
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                if (child.name == name) return child;
            return null;
        }

        private void HideAllCameras()
        {
            SetActive(firstPersonCamera, false);
            SetActive(firstPersonCameraAdvanced, false);
            SetActive(firstPersonCameraProfessional, false);
            SetActive(thirdPersonCamera, false);
            SetActive(thirdPersonCameraAdvanced, false);
            SetActive(thirdPersonCameraProfessional, false);
        }

        private static void SetCameraTier(GameObject basic, GameObject advanced, GameObject professional,
            bool active, CameraTier tier)
        {
            SetActive(basic, false);
            SetActive(advanced, false);
            SetActive(professional, false);
            if (!active || tier == CameraTier.None) return;

            GameObject selected;
            if (tier == CameraTier.Professional)
                selected = professional != null ? professional : advanced != null ? advanced : basic;
            else if (tier == CameraTier.Advanced)
                selected = advanced != null ? advanced : basic;
            else
                selected = basic;
            SetActive(selected, selected != null);
        }

        private static void SetRendererGroup(Renderer[] renderers, bool enabled, bool shadowsOnly)
        {
            if (renderers == null) return;
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                renderer.enabled = enabled;
                if (enabled)
                    renderer.shadowCastingMode = shadowsOnly ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }
        }

        private static void SetActive(GameObject target, bool active)
        {
            if (target != null && target.activeSelf != active) target.SetActive(active);
        }
    }
}
