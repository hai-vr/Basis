using Unity.Scripting.LifecycleManagement;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Basis.Scripts.BasisSdk.MeshRegions;
using HVR.Basis.Comms;
using HVR.Basis.Comms.HVRUtility;
using Basis.Scripts.LayeredControl;
#if HVR_VIXXY_IS_IN_BASIS
using Basis.Scripts.BasisSdk;
#endif
using UnityEngine;
using Object = UnityEngine.Object;

// UGC Rule: GameObjects and Components referenced by this class should be treated defensively as being UGC at runtime:<br/>
// - There may be null values in the arrays, as they may be unreliable user input or removed as part of a build process (e.g. EditorOnly),<br/>
// - Non-null values in the array may reference objects that will be destroyed later, so treat objects and components as potentially destroyable,<br/>
// - Similarly to animation, it is fine for the user to define rules that cannot apply (i.e. setting a material property on a type that isn't a Renderer,
//   referencing a field on a type that cannot exist, etc.); do not treat those as errors,<br/>
// - Do not treat anything else defensively than the above points, which are expectations of this specific system.
namespace HVR.Vixxy
{
    /// This is a user-accessible toggle system.<br/>
    /// <br/>
    /// This component listens to a value in an address, which toggles and applies user-defined values in the properties of some objects accordingly.<br/>
    /// If there are material properties to be changed, those changes are staged into the HVROrchestrator component, which then applies a material property block
    /// to the renderer once after all changes have been received for that frame.<br/>
    [AutoStaticsCleanup]
    public partial class HVRVixxyControl : MonoBehaviour, IHVRVixxyActuator, IHVRInitializable
    {
        /// A material swap is a property of a renderer with a Material value, named like Unity's serialized path of a material slot:
        /// m_Materials.Array.data[2] is the third slot.
        internal const string MaterialSwapPrefix = "m_Materials.Array.data[";

        internal static bool TryParseMaterialSwap(HVRVixxyPropertyBase property, out int slot)
        {
            slot = -1;
            if (property.variant != HVRVixxyPropertyVariant.Standard) return false;
            var name = property.propertyName;
            if (name == null || !name.StartsWith(MaterialSwapPrefix) || !name.EndsWith("]")) return false;
            return int.TryParse(name.Substring(MaterialSwapPrefix.Length, name.Length - MaterialSwapPrefix.Length - 1), out slot);
        }

        // Licensing notes:
        // Portions of the code below originally comes from portions of a proprietary software that I (Haï~) am the author of,
        // and is notably used in "Vixen" (2023-2024).
        // The code below is released under the same terms as the LICENSE file of dev.hai-vr.basis.comms, which is MIT,
        // including the specific portions of the code that originally came from "Vixen".

        // Runtime only
        private Component _avatarNullable;
        private HVRAvatarComms _avatarComms;
        private HVRVariableStore _variableStore;

        private Transform _context;
        private HVRActuatorRegistrationToken _registeredActuator;

        // Layers: every property and activation of this control is a layer of the avatar's BasisLayeredControl, with the priority below.
        private BasisLayeredControl _layered;
        private static readonly ControlledAccessor[] ToggleAccessor = { new ControlledAccessor { type = ControlledAccessorType.Toggle } };

        internal float _previousValue;
        internal float _objectiveValue;
        internal float _actuatedValue;
        /// The value the control acts with now (in play mode, once initialized).
        internal float ActuatedValue => _actuatedValue;

        // Component condition: while it overrides this control, the value of the address is kept aside and does not act.
        private bool _isConditionOverridingThis;
        private float _clampedAddressValue;

        [NonSerialized] internal string Address;
        [NonSerialized] internal int AddressId;
        [NonSerialized] internal bool HasMoreThanTwoChoices;
        [NonSerialized] internal int ActualNumberOfChoices;
        [NonSerialized] internal bool IsInitialized;
        [NonSerialized] internal bool WasAvatarReadyApplied;
        [NonSerialized] internal bool IsWearer;
        [NonSerialized] internal List<int> ChoiceIndexOrderedByValue;
        [NonSerialized] internal float MinimumValue;
        [NonSerialized] internal float MaximumValue;
        [NonSerialized] internal List<HVRVixxyFilterBase> Filters;
        [NonSerialized] internal HVRComponentCondition ComponentConditionNullable;

        [NonSerialized] internal bool Networked;
        [NonSerialized] internal HVRVixxyNetworkingType NetworkingType;

        [SerializeField] internal bool InterpolateFromChoiceApplies; // Only serializable for debug purposes
        [SerializeField] internal int InterpolateFromChoice; // Only serializable for debug purposes
        [SerializeField] internal float InterpolateFromChoiceAmount01; // Only serializable for debug purposes

        public void Awake()
        {
            if (_avatarNullable == null)
            {
                _avatarNullable = HVRCommsUtil.GetAvatar(this);
            }
#if HVR_HAS_HVR_INTEGRATION
            if (_avatarNullable != null)
            {
                (_avatarNullable as HVR.UGC.HVRUGCAvatar).OnFullyInitialized += HVRAvatarComms.FlagHVRFullyInitialized;
            }
#endif
#if HVR_VIXXY_IS_IN_BASIS
            // null avatar can happen in testing scenes, where the control is outside an avatar.
            // We don't want to treat this as being an error.
            _avatarNullable = GetComponentInParent<BasisAvatar>(true);

            if (_avatarNullable == null)
            {
                // If there is NO avatar, then we run the Avatar Ready callback ourselves, because this means we're in a test scene.
                OnHVRAvatarReady(false);
            }
#endif
        }

        public void OnHVRAvatarReady(bool isWearer)
        {
#if HVR_VIXXY_IS_IN_BASIS
            // We need to do this here too, because if the VixxyControl is by default OFF, we need this to initalize ourselves. (WasAvatarReadyApplied is separate from IsInitialized)
            _avatarNullable = HVRCommsUtil.GetAvatar(this);
            _avatarComms = HVRCommsUtil.GetComms(this);
#endif

            orchestrator = VixxySetup.EnsureInitialized(this, isWearer);
            _context = orchestrator.Context();

            if (ComponentConditionNullable != null) ComponentConditionNullable.OnConditionChanged -= WhenConditionChanged;
            TryGetComponent<HVRComponentCondition>(out ComponentConditionNullable);
            if (ComponentConditionNullable != null) ComponentConditionNullable.OnConditionChanged += WhenConditionChanged;
            _isConditionOverridingThis = false;
            // The orchestrator sits inside the avatar (or is the scene's own), so this is the avatar's BasisLayeredControl.
            _layered = BasisLayeredControl.GetOrCreate(orchestrator);

            Address = CalculateAddress();
            AddressId = HVRAddress.AddressToId(Address);

            // Bake the choices.
            FigureOutActualNumberOfChoices(out var hasMoreThanTwoChoices, out var actualNumberOfChoices);
            HasMoreThanTwoChoices = hasMoreThanTwoChoices;
            ActualNumberOfChoices = actualNumberOfChoices;
            MinimumValue = Min();
            MaximumValue = Max();

            InterpolateFromChoiceApplies = false;
            InterpolateFromChoice = 0;
            InterpolateFromChoiceAmount01 = 0f;

            Networked = networked && !HVRAddress.IsSystemAddressName(Address) && !orchestrator.IsMeasurementAddress(AddressId);
            NetworkingType = Networked ? advancedNetworking : HVRVixxyNetworkingType.Automatic;

            // Bake the subjects
            // UGC Rule: Sanitize arrays.
            activations ??= Array.Empty<HVRVixxyActivation>();
            subjects ??= Array.Empty<HVRVixxySubject>();
            filters ??= new List<HVRVixxyFilterBase>();
            HVR_VixxyUtil.SanitizeFieldOfTypeSerializeReference(filters);
            if (transition == HVRVixxyTransitionMode.None)
            {
                Filters = new List<HVRVixxyFilterBase>();
            }
            else if (transition == HVRVixxyTransitionMode.Advanced)
            {
                Filters = filters;
            }
            else // Simplified
            {
                var newFilters = new List<HVRVixxyFilterBase>();
                if (transitionDuration > 0f)
                {
                    newFilters.Add(new HVRMoveTowardsVixxyFilter
                    {
                        secondsPerUnit = (MaximumValue - MinimumValue) * transitionDuration
                    });
                    newFilters.Add(new HVRCurveVixxyFilter
                    {
                        curve = AnimationCurve.EaseInOut(MinimumValue, MinimumValue, MaximumValue, MaximumValue)
                    });
                }
                Filters = newFilters;
            }
            BakeControlSubjectsAndActivationsForRuntime();

            if (_avatarNullable != null)
            {
                ApplyAvatarReady(isWearer);
            }

            if (Networked)
            {
                orchestrator.RequireNetworked(AddressId, NetworkingType, defaultValue, MinimumValue, MaximumValue);
            }

            _variableStore = _avatarComms != null ? _avatarComms.VariableStore : AcquisitionService.SceneInstance.VariableStore;

            IsInitialized = true;
            // The control runs whatever its own enabled state, or the active state of its GameObject and its parents: a toggle control
            // can sit inside the hierarchy it turns off.
            _variableStore.SubmitOrDefineDefaultValue(AddressId, defaultValue);

            _registeredActuator = orchestrator.RegisterActuator(AddressId, this, OnImplicitAddressUpdated);
            if (ComponentConditionNullable != null) orchestrator.RegisterComponentCondition(ComponentConditionNullable);
            _clampedAddressValue = defaultValue;
            _previousValue = HVR_VixxyUtil.BogusInitializationNumber; // The first value received always goes through, even if it is 0.
            _objectiveValue = defaultValue;
            if (Filters.Count == 0)
            {
                _actuatedValue = defaultValue;
            }
            else
            {
                PrimeFilters();
            }
        }

        public string CalculateAddress()
        {
            return address.TryResolvePath(out var resolvedPath) ? resolvedPath : GenerateAddressFromPath();
        }

        public List<Object> ListAssets()
        {
            var results = choices
                .Select(control => control.icon as Object)
                .Concat(subjects
                    .SelectMany(subject => subject.properties)
                    // Unusual, but happens if a property was created in a newer version, and then downgraded. Since we're in edit mode, sanitization is not yet in effect.
                    .Where(property => property != null)
                    .SelectMany(property => property.ListAssets()))
                .Where(that => that != null)
                .Distinct()
                .ToList();

            return results;
        }

        private void FigureOutActualNumberOfChoices(out bool hasMoreThanTwoChoices, out int actualNumberOfChoices)
        {
            hasMoreThanTwoChoices = NumberOfChoices > 2;
            actualNumberOfChoices = hasMoreThanTwoChoices ? NumberOfChoices : 2;
        }

        public void OnHVRReadyBothAvatarAndNetwork(bool isWearer)
        {
            orchestrator.SignalHVRReadyBothAvatarAndNetwork(isWearer);
        }

        private void OnDestroy()
        {
            if (!IsInitialized) return;

            if (_registeredActuator != null)
            {
                orchestrator.UnregisterActuator(_registeredActuator);
                _registeredActuator = null;
            }
            if (ComponentConditionNullable != null)
            {
                ComponentConditionNullable.OnConditionChanged -= WhenConditionChanged;
                orchestrator.UnregisterComponentCondition(ComponentConditionNullable);
                ComponentConditionNullable = null;
            }
            ReleaseAllLayers();
        }

        private void WhenConditionChanged(HVRComponentConditionEffect effect, float priorityValue)
        {
            if (effect == HVRComponentConditionEffect.OverrideValue)
            {
                _isConditionOverridingThis = true;
                if (Mathf.Approximately(priorityValue, _previousValue)) return;
                ReevaluateObjectives(priorityValue);
            }
            else
            {
                // Back to the value of the address.
                _isConditionOverridingThis = false;
                if (Mathf.Approximately(_clampedAddressValue, _previousValue)) return;
                ReevaluateObjectives(_clampedAddressValue);
            }
            orchestrator.PassActuatorChanged(this);
        }

        private void ApplyAvatarReady(bool isWearer)
        {
            WasAvatarReadyApplied = true;
            IsWearer = isWearer;
        }

        private string GenerateAddressFromPath()
        {
            var componentIndex = Array.IndexOf(transform.GetComponents<HVRVixxyControl>(), this);
            var path = HVR_VixxyUtil.ResolveRelativePath(orchestrator.Context().transform, transform);
            var newAddress = $"{path}@{HVR_VixxyUtil.SimpleSha1(path)}+{componentIndex}";
            return newAddress;
        }

        /// Called by the Editor when a serialized property changes due to live edits. This is not to be invoked by anything else.
        internal void DebugOnly_ReBakeControl()
        {
            var calculateAddress = CalculateAddress();
            var addressChanged = Address != calculateAddress;
            if (addressChanged)
            {
                Address = calculateAddress;
                AddressId = HVRAddress.AddressToId(Address);

                if (IsInitialized && _registeredActuator != null)
                {
                    orchestrator.UnregisterActuator(_registeredActuator);
                    _registeredActuator = orchestrator.RegisterActuator(AddressId, this, OnImplicitAddressUpdated);
                }
            }

            BakeControlSubjectsAndActivationsForRuntime();
        }

        private void BakeControlSubjectsAndActivationsForRuntime()
        {
            ReleaseAllLayers(); // Live edits bake again.
            {
                var choiceList = choices.ToList();
                ChoiceIndexOrderedByValue = choiceList
                    .OrderBy(choice => choice.value)
                    .Select(choice => choiceList.IndexOf(choice))
                    .ToList();
            }

            // In this phase, we do all the checks, so that when actuation is requested (this might be as expensive
            // as running every frame), we don't need to do type checks or other work.
            // This means that we need to catch all invalid cases.
            foreach (var activation in activations)
            {
                activation.choices ??= new bool[ActualNumberOfChoices];
                if (activation.choices.Length != ActualNumberOfChoices)
                {
                    Array.Resize(ref activation.choices, ActualNumberOfChoices);
                }
                activation.EnsureOpacityCount(ActualNumberOfChoices);
                if (activation.component == null)
                {
                    activation.IsApplicable = false;
                    activation.BakeResult = HVRVixxyActivationBakeResult.ComponentOrGameObjectIsMissing;
                    continue;
                }
                if (!HVR_VixxyPermitted.IsPermitted(activation.component.GetType().FullName))
                {
                    activation.IsApplicable = false;
                    activation.BakeResult = HVRVixxyActivationBakeResult.TypeIsNotPermitted;
                    continue;
                }
                if (activation.component.GetType() == typeof(Transform) && _avatarNullable != null && _avatarNullable.gameObject == activation.component.gameObject)
                {
                    activation.IsApplicable = false;
                    activation.BakeResult = HVRVixxyActivationBakeResult.CannotToggleRootGameObject;
                    continue;
                }

                activation.IsApplicable = true;
                activation.BakeResult = HVRVixxyActivationBakeResult.Success;
            }

            foreach (var subject in subjects)
            {
                // UGC Rule: Sanitize input arrays.
                subject.targets ??= Array.Empty<GameObject>();
                subject.childrenOf ??= Array.Empty<GameObject>();
                subject.exceptions ??= Array.Empty<GameObject>();
                subject.properties ??= new List<HVRVixxyPropertyBase>();
                HVR_VixxyUtil.SanitizeFieldOfTypeSerializeReference(subject.properties);

                BakeSubjectAffectedObjects(subject, _context);

                if (subject.BakedObjects.Count == 0)
                {
                    subject.IsApplicable = false;
                    subject.BakeResult = HVRVixxySubjectsBakeResult.NoBakedObjects;

                    foreach (var property in subject.properties)
                    {
                        property.IsApplicable = false;
                        property.BakeResult = HVRVixxyPropertyBakeResult.SubjectHasNoBakedObjects;
                    }

                    continue;
                }

                var isAnyPropertyApplicable = false;

                for (var index = 0; index < subject.properties.Count; index++)
                {
                    var property = subject.properties[index];
                    if (property is HVRVixxyPropertyColor32 legacyColor32) // Fix an issue where HDR colors were incorrectly specified as Color32
                    {
                        HVRLogging.Debug($"In HVRVixxyControl {name}, converting property Color32 to ColorHDR");
                        subject.properties[index] = new HVRVixxyPropertyColorHDR
                        {
                            choices = legacyColor32.choices.Select(color32 => (Color)color32).ToArray(),
                            interpolation = legacyColor32.interpolation,
                        };
                    }

                    var bakeResult = BakeProperty(property, subject);
                    var isApplicable = bakeResult == HVRVixxyPropertyBakeResult.Success;
                    property.IsApplicable = isApplicable;
                    property.BakeResult = bakeResult;

                    isAnyPropertyApplicable |= isApplicable;
                }

                subject.IsApplicable = isAnyPropertyApplicable;
                subject.BakeResult = isAnyPropertyApplicable ? HVRVixxySubjectsBakeResult.Success : HVRVixxySubjectsBakeResult.NoPropertyIsApplicable;
            }

            RegisterLayers();
        }

        private static void BakeSubjectAffectedObjects(HVRVixxySubject subject, Transform context)
        {
            subject.BakedObjects = ResolveSubjectObjects(subject, context);
        }

        /// The objects a subject designates. Has no side effect, so the editor can use it too.
        internal static List<GameObject> ResolveSubjectObjects(HVRVixxySubject subject, Transform context)
        {
            var bakedObjects = new List<GameObject>();

            switch (subject.selection)
            {
                case HVRVixxySelection.Normal:
                {
                    if (subject.targets != null) bakedObjects.AddRange(subject.targets);
                    break;
                }
                case HVRVixxySelection.RecursiveSearch:
                {
                    // TODO: Prevent out-of-context searches

                    var exceptions = (subject.exceptions ?? Array.Empty<GameObject>()).Where(o => o != null).ToHashSet();
                    foreach (var childrenRoot in subject.childrenOf ?? Array.Empty<GameObject>())
                    {
                        if (childrenRoot != null) // UGC rule.
                        {
                            var allTransforms = childrenRoot.GetComponentsInChildren<Transform>(true);
                            foreach (var t in allTransforms)
                            {
                                if (!exceptions.Contains(t.gameObject))
                                {
                                    bakedObjects.Add(t.gameObject);
                                }
                            }
                        }
                    }
                    break;
                }
                case HVRVixxySelection.Everything:
                {
                    var exceptions = (subject.exceptions ?? Array.Empty<GameObject>()).Where(o => o != null).ToHashSet();
                    var allTransforms = context.GetComponentsInChildren<Transform>(true);
                    foreach (var t in allTransforms)
                    {
                        if (!exceptions.Contains(t.gameObject))
                        {
                            bakedObjects.Add(t.gameObject);
                        }
                    }
                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException();
            }

            HVR_VixxyUtil.RemoveDestroyedFromList(bakedObjects); // Following the UGC rule; see class header.

            return bakedObjects;
        }

        private HVRVixxyPropertyBakeResult BakeProperty(HVRVixxyPropertyBase property, HVRVixxySubject subject)
        {
            if (!HVR_VixxyPermitted.IsTypeOfPropertyValuePermitted(property)) return HVRVixxyPropertyBakeResult.TypeOfPropertyValueIsNotPermitted;
            if (!HVR_VixxyPermitted.IsPermitted(property.fullClassName)) return HVRVixxyPropertyBakeResult.TypeIsNotPermitted;
            if (!HVR_ComponentDictionary.TryGetComponentType(property.fullClassName, out var foundType)) return HVRVixxyPropertyBakeResult.TypeNotFound;

            if (!property.ValidateBasedOnNumberOfChoices(ActualNumberOfChoices))
            {
                return HVRVixxyPropertyBakeResult.InconsistentNumberOfChoices;
            }

            property.EnsureOpacityCount(ActualNumberOfChoices);

            var affectsMaterialPropertyBlock = property.variant == HVRVixxyPropertyVariant.MaterialProperty;
            var affectsBlendShape = property.variant == HVRVixxyPropertyVariant.BlendShape;
            var affectsMeshRegion = property.variant == HVRVixxyPropertyVariant.MeshRegion;
            var affectsMaterialSwap = property.variant == HVRVixxyPropertyVariant.Standard
                                      && property.propertyName != null && property.propertyName.StartsWith(MaterialSwapPrefix);

            // UGC: Detect misconfiguration oddities
            if (affectsMaterialPropertyBlock && !typeof(Renderer).IsAssignableFrom(foundType))
            {
                return HVRVixxyPropertyBakeResult.MaterialPropertyBlockCanOnlyBeUsedOnRenderers;
            }
            if (affectsBlendShape && foundType != typeof(SkinnedMeshRenderer))
            {
                return HVRVixxyPropertyBakeResult.BlendShapeCanOnlyBeUsedOnSkinnedMeshRenderers;
            }

            if (affectsMeshRegion && foundType != typeof(BasisMeshRegionSelector))
            {
                return HVRVixxyPropertyBakeResult.MeshRegionCanOnlyBeUsedOnMeshRegionComponents;
            }
            if (affectsMeshRegion && property is not HVRVixxyPropertyBool)
            {
                return HVRVixxyPropertyBakeResult.MeshRegionCanOnlyBeUsedWithBoolType;
            }
            if (affectsMaterialSwap && !typeof(Renderer).IsAssignableFrom(foundType))
            {
                return HVRVixxyPropertyBakeResult.MaterialSwapCanOnlyBeUsedOnRenderers;
            }
            if (affectsMaterialSwap && property is not HVRVixxyPropertyMaterial)
            {
                return HVRVixxyPropertyBakeResult.MaterialSwapCanOnlyBeUsedWithMaterialType;
            }
            if (affectsMaterialSwap && !TryParseMaterialSwap(property, out _))
            {
                return HVRVixxyPropertyBakeResult.MaterialSwapIndexIsNotParseable;
            }

            var useSkinnedMeshRendererLeniency = affectsMaterialPropertyBlock && (foundType == typeof(SkinnedMeshRenderer) || foundType == typeof(MeshRenderer));
            var skinnedMeshRendererLeniencyOtherType = useSkinnedMeshRendererLeniency
                ? (foundType == typeof(SkinnedMeshRenderer) ? typeof(MeshRenderer) : typeof(SkinnedMeshRenderer))
                : null;

            var foundComponents = new List<Component>();
            foreach (var bakedObject in subject.BakedObjects)
            {
                var foundComponent = bakedObject.TryGetComponent(foundType, out var component);
                if (!foundComponent && useSkinnedMeshRendererLeniency)
                {
                    foundComponent = bakedObject.TryGetComponent(skinnedMeshRendererLeniencyOtherType, out component);
                }
                if (foundComponent) // This is *NOT* UGC Rule. Some of the targets just may not have that component, especially the non-first objects, and recursive searches.
                {
                    foundComponents.Add(component);
                }
            }

            if (foundComponents.Count <= 0) return HVRVixxyPropertyBakeResult.NoObjectsHasThatComponent;

            if (affectsMaterialPropertyBlock)
            {
                property.KindMarker = HVRKindMarker.AffectsMaterialPropertyBlock;
            }
            else if (affectsBlendShape)
            {
                var nonApplicableComponents = new List<Component>();
                var smrToIndex = new Dictionary<SkinnedMeshRenderer, int>();
                foreach (var component in foundComponents)
                {
                    var smr = (SkinnedMeshRenderer)component;
                    var sharedMesh = smr.sharedMesh;
                    if (sharedMesh != null)
                    {
                        var blendShapeIndex = sharedMesh.GetBlendShapeIndex(property.propertyName);
                        if (blendShapeIndex != -1)
                        {
                            smrToIndex[smr] = blendShapeIndex;
                        }
                        else
                        {
                            nonApplicableComponents.Add(component);
                        }
                    }
                    else
                    {
                        nonApplicableComponents.Add(component);
                    }
                }

                foreach (var nonApplicableComponent in nonApplicableComponents)
                {
                    foundComponents.Remove(nonApplicableComponent);
                }

                if (foundComponents.Count == 0) return HVRVixxyPropertyBakeResult.NoSkinnedMeshRendererHasThisBlendShape;

                property.KindMarker = HVRKindMarker.BlendShape;
            }
            else if (affectsMeshRegion)
            {
                // The region must exist on the component: the others take no part. The index is found once, here.
                var indexOfComponent = new Dictionary<Component, int>();
                foreach (var component in foundComponents)
                {
                    var regions = (BasisMeshRegionSelector)component;
                    regions.EnsureState();
                    var index = regions.IndexOfRegion(property.propertyName);
                    if (index >= 0 && index < regions.regionVisible.Length) indexOfComponent[component] = index;
                }
                foundComponents.RemoveAll(component => !indexOfComponent.ContainsKey(component));
                if (foundComponents.Count == 0) return HVRVixxyPropertyBakeResult.NoComponentHasThatMeshRegion;

                property.MeshRegionIndexOfComponent = indexOfComponent;
                property.KindMarker = HVRKindMarker.MeshRegionAccess;
            }
            else if (affectsMaterialSwap)
            {
                TryParseMaterialSwap(property, out var slot);
                if (slot < 0) return HVRVixxyPropertyBakeResult.MaterialSwapIsOutOfBounds;

                // Only the renderers that have that slot take part.
                foundComponents.RemoveAll(component => ((Renderer)component).sharedMaterials.Length <= slot);
                if (foundComponents.Count == 0) return HVRVixxyPropertyBakeResult.MaterialSwapIsOutOfBounds;

                property.MaterialIndex = slot;
                property.KindMarker = HVRKindMarker.MaterialSwapAccess;
            }
            else
            {
                var fieldInfoNullable = GetFieldInfoOrNull(foundType, property.propertyName);
                if (fieldInfoNullable != null)
                {
                    if (!HVR_VixxyPermitted.AllowArbitraryFieldAccess
                        && !HVR_VixxyPermitted.IsStandardAccessPermitted(property.fullClassName, property.propertyName))
                    {
                        return HVRVixxyPropertyBakeResult.FieldAccessIsNotPermitted;
                    }

                    property.FieldIfMarkedAsFieldAccess = fieldInfoNullable;
                    property.KindMarker = HVRKindMarker.FieldAccess;
                }
                else
                {
                    if (!HVR_VixxyPermitted.AllowArbitraryPropertyAccess
                        && !HVR_VixxyPermitted.IsStandardAccessPermitted(property.fullClassName, property.propertyName))
                    {
                        return HVRVixxyPropertyBakeResult.PropertyAccessIsNotPermitted;
                    }

                    var propertyInfoNullable = GetPropertyInfoOrNull(foundType, property.propertyName);
                    if (propertyInfoNullable == null) return HVRVixxyPropertyBakeResult.NoFieldNorPropertyMatches;

                    if (typeof(Array).IsAssignableFrom(propertyInfoNullable.PropertyType))
                    {
                        // TODO: Add special handling for modifying the slots of arrays?
                    }

                    property.TPropertyIfMarkedAsTPropertyAccess = propertyInfoNullable;
                    property.KindMarker = HVRKindMarker.PropertyAccess;
                }
            }

            property.FoundType = foundType;
            property.FoundComponents = foundComponents;

            return HVRVixxyPropertyBakeResult.Success;
        }

        private void OnImplicitAddressUpdated(float value)
        {
            // It's good to do this, because:
            // - this avoids unnecessary actuations, we don't want to modify objects in the scene when not necessary,
            // - if the packets get quantized within range, it gets clamped to the address' min and max of all controls, so we should also clamp here.
            // However, orchestrator.PassAddressUpdated operates per-address. It might actuate this if another actuator occupies a different range.
            if (value < MinimumValue) value = MinimumValue;
            else if (value > MaximumValue) value = MaximumValue;

            _clampedAddressValue = value;
            if (_isConditionOverridingThis) return;

            // This function can be called multiple times with the same value (e.g. values submitted by an external program).
            // Only proceed if there's a substantial change.
            if (Mathf.Approximately(value, _previousValue)) return;
            ReevaluateObjectives(value);

            orchestrator.PassAddressUpdated(AddressId);
        }

        private void ReevaluateObjectives(float value)
        {
            _previousValue = value;
            _objectiveValue = value;
            if (Filters.Count == 0)
            {
                _actuatedValue = _objectiveValue;
            }
        }

        public bool HasFilters()
        {
            return Filters.Count > 0;
        }

        private void PrimeFilters()
        {
            var filteredValue = _objectiveValue;
            foreach (var filter in Filters)
            {
                filteredValue = filter.isTimeFilter ? filter.PrimeFilter(_objectiveValue) : filter.Filter(filteredValue);
            }
            _actuatedValue = filteredValue;
        }

        public HVRVixxyActuatorApplyFilterResult ApplyFilters(float deltaTime)
        {
            if (Filters.Count == 0) throw new InvalidOperationException("ApplyFilters must never be called when there are no filters, this indicates a programming error.");

            var filterNeedsCheckNextTick = false;

            var filteredValue = _objectiveValue;
            foreach (var filter in Filters)
            {
                if (filter.isTimeFilter)
                {
                    var filtered = filter.TimeFilter(filteredValue, deltaTime);
                    filteredValue = filtered.result;
                    if (filtered.needsCheckNextTick)
                    {
                        filterNeedsCheckNextTick = true;
                    }
                }
                else
                {
                    filteredValue = filter.Filter(filteredValue);
                }
            }

            var actuatorNeedsUpdate = !Mathf.Approximately(_actuatedValue, filteredValue);
            _actuatedValue = filteredValue;

            return new HVRVixxyActuatorApplyFilterResult
            {
                actuatorNeedsUpdate = actuatorNeedsUpdate,
                filterNeedsCheckNextTick = filterNeedsCheckNextTick
            };
        }

        public void Actuate()
        {
            ResolveChoices(_actuatedValue, out var inactiveIndex, out var activeIndex, out var amount01, out var isTwoChoices, out var isExactChoice);

            // Opacity rules (user design, 2026-11-21): every toggle and property uses the opacities the user set per choice (1 by default), and
            // nothing else. A layer whose opacity is 0 is ignored whatever its value, so then only the opacity is set.

            foreach (var activation in activations)
            {
                if (!activation.IsApplicable || activation.Layer == null) continue;

                // A control only decides the objects that have an opacity for the choices we are between.
                var inactiveOpacity = activation.OpacityOf(inactiveIndex);
                var activeOpacity = activation.OpacityOf(activeIndex);
                var activationOpacity = Mathf.Lerp(inactiveOpacity, activeOpacity, amount01);
                if (activationOpacity <= 0f)
                {
                    activation.Layer.SetOpacity(0f);
                    continue;
                }

                // A choice with no opacity has no state: it does not take part in the interpolation, only the other one counts.
                bool state;
                if (inactiveOpacity <= 0f) state = activation.choices[activeIndex];
                else if (activeOpacity <= 0f) state = activation.choices[inactiveIndex];
                else state = ActivationState(activation, inactiveIndex, activeIndex, amount01, isTwoChoices);
                activation.Layer.SetValue(LayeredValue.Of(state), activationOpacity);
            }

            foreach (var subject in subjects)
            {
                if (!subject.IsApplicable) continue;

                foreach (var property in subject.properties)
                {
                    if (!property.IsApplicable || property.Layers == null) continue;
                    var from = inactiveIndex;
                    var to = activeIndex;
                    var amount = amount01;
                    var exact = isExactChoice;
                    // A control only decides the properties that have an opacity for the choices we are between.
                    var inactiveOpacity = property.OpacityOf(inactiveIndex);
                    var activeOpacity = property.OpacityOf(activeIndex);
                    var propertyOpacity = Mathf.Lerp(inactiveOpacity, activeOpacity, amount01);

                    // A choice with no opacity has no value: it does not take part in the interpolation, only the other one counts.
                    if (!ResolveExistingChoices(inactiveOpacity, activeOpacity, ref from, ref to, ref amount, ref exact)) propertyOpacity = 0f;

                    if (propertyOpacity <= 0f) SetLayers(property, LayeredValue.Null, 0f, true);
                    else SetLayers(property, ResolveValue(property, from, to, amount, exact, _actuatedValue), propertyOpacity);
                }
            }
        }

        /// A choice whose opacity is 0 has no value, so it must not take part in interpolation. When only one of the two
        /// choices exists, the result is that choice alone, whatever the amount (the opacity is what fades in or out).
        /// Returns false when neither of the two choices exists.
        private static bool ResolveExistingChoices(float inactiveOpacity, float activeOpacity, ref int inactiveIndex, ref int activeIndex, ref float amount01, ref bool isExactChoice)
        {
            var inactiveExists = inactiveOpacity > 0f;
            var activeExists = activeOpacity > 0f;
            if (inactiveExists && activeExists) return true;
            if (!inactiveExists && !activeExists) return false;

            if (inactiveExists) activeIndex = inactiveIndex;
            else inactiveIndex = activeIndex;
            amount01 = 0f;
            isExactChoice = true;
            return true;
        }

        /// Figures out between which two choices an actuated value is, and how far.
        /// isTwoChoices: the control has only the default two choices. isExactChoice: the value is a single choice, not a blend.
        private void ResolveChoices(float actuatedValue, out int inactiveIndex, out int activeIndex, out float amount01, out bool isTwoChoices, out bool isExactChoice)
        {
            isTwoChoices = !HasMoreThanTwoChoices;
            isExactChoice = false;
            if (isTwoChoices)
            {
                inactiveIndex = HVRVixxyPropertyBase.InactiveIndex;
                activeIndex = HVRVixxyPropertyBase.ActiveIndex;
                // FIXME: We really need to figure out how actuators sample values from their dependents.
                amount01 = Mathf.InverseLerp(choices[inactiveIndex].value, choices[activeIndex].value, actuatedValue);
                return;
            }

            if (InterpolateFromChoiceApplies)
            {
                var storedIntValue = Mathf.RoundToInt(actuatedValue);
                inactiveIndex = InterpolateFromChoice;
                activeIndex = storedIntValue < 0 ? 0 : (storedIntValue >= ActualNumberOfChoices ? ActualNumberOfChoices - 1 : storedIntValue);
                amount01 = InterpolateFromChoiceAmount01;
                return;
            }

            var lerpFromChoiceIndex = -1;
            var lerpToChoiceIndex = -1;
            if (actuatedValue > choices[ChoiceIndexOrderedByValue[0]].value)
            {
                for (var i = 0; i < ChoiceIndexOrderedByValue.Count - 1; i++)
                {
                    var toChoiceIndex = ChoiceIndexOrderedByValue[i + 1];
                    var toChoice = choices[toChoiceIndex];
                    if (actuatedValue < toChoice.value)
                    {
                        // We're between two choices
                        lerpFromChoiceIndex = ChoiceIndexOrderedByValue[i];
                        lerpToChoiceIndex = toChoiceIndex;
                        break;
                    }
                }

                if (lerpToChoiceIndex == -1)
                {
                    // We're above the maximum value
                    lerpFromChoiceIndex = ChoiceIndexOrderedByValue[^1];
                    lerpToChoiceIndex = ChoiceIndexOrderedByValue[^1];
                }
            }
            else
            {
                // We're below the minimum value
                lerpFromChoiceIndex = ChoiceIndexOrderedByValue[0];
                lerpToChoiceIndex = lerpFromChoiceIndex;
            }

            inactiveIndex = lerpFromChoiceIndex;
            activeIndex = lerpToChoiceIndex;
            isExactChoice = lerpFromChoiceIndex == lerpToChoiceIndex;
            amount01 = isExactChoice ? 0f : Mathf.InverseLerp(choices[lerpFromChoiceIndex].value, choices[lerpToChoiceIndex].value, actuatedValue);
        }

        private static LayeredValue ResolveValue(HVRVixxyPropertyBase property, int inactiveIndex, int activeIndex, float amount01, bool isExactChoice, float actuatedValue)
        {
            return isExactChoice
                ? property.GetValueForChoice(inactiveIndex)
                : property.CalculateLerpValue(amount01, inactiveIndex, activeIndex, actuatedValue);
        }

        private bool ActivationState(HVRVixxyActivation activation, int inactiveIndex, int activeIndex, float amount01, bool isTwoChoices)
        {
            bool inactivity;
            bool activity;
            if (isTwoChoices)
            {
                // Only the choice that is active counts; the inactive state is its opposite.
                inactivity = !activation.choices[activeIndex];
                activity = activation.choices[activeIndex];
            }
            else
            {
                inactivity = activation.choices[inactiveIndex];
                activity = activation.choices[activeIndex];
                if (inactivity == activity) return inactivity;
            }

            var target = activity ? 1f : 0f;
            switch (activation.threshold)
            {
                case ActivationThreshold.Blended: return Mathf.Abs(target - amount01) < 1f;
                case ActivationThreshold.Strict: return Mathf.Approximately(target, amount01);
                default: throw new ArgumentOutOfRangeException();
            }
        }

        private void SetLayers(HVRVixxyPropertyBase property, in LayeredValue value, float opacity, bool transparent = false)
        {
            var components = property.FoundComponents;
            var layers = property.Layers;
            var needsCleanup = false;
            var count = components.Count;
            for (var i = 0; i < count; i++)
            {
                // Defensive check in case of external destruction.
                if (null == components[i]) { needsCleanup = true; continue; }
                if (transparent) layers[i].SetOpacity(0f);
                else layers[i].SetValue(value, opacity);
            }

            if (!needsCleanup) return;
            for (var i = components.Count - 1; i >= 0; i--)
            {
                if (null != components[i]) continue;
                layers[i].Release();
                layers.RemoveAt(i);
                components.RemoveAt(i);
            }
            if (components.Count == 0)
            {
                property.IsApplicable = false;
                // TODO: Also invalidate the subject if no property of that subject is applicable
            }
        }

        /// Registers one layer per applicable activation and per component of each applicable property, in the avatar's BasisLayeredControl.
        /// Vixxy gives no base value: the base of a property (what shows when no layer covers it) is the state the object had when the
        /// property was first registered, so it does not depend on which control registers first.
        private void RegisterLayers()
        {
            if (_layered == null) return;

            // The priority is decided by each toggle and each property change: when all of its opacities are 1 it has the normal priority
            // (the control's place in the hierarchy); when at least one is below 1 it has the high priority, above every normal one.
            var highPriority = orchestrator.GetControlPriority(this, true);
            var normalPriority = orchestrator.GetControlPriority(this, false);
            int PriorityOf(bool isFullyOpaque) => isFullyOpaque ? normalPriority : highPriority;

            foreach (var activation in activations)
            {
                if (!activation.IsApplicable) continue;

                // A toggled object that has no opacity for any choice has no say: it is as if it was not there.
                if (!activation.HasAnyOpacity()) continue;

                activation.Layer = _layered.Register(activation.component, ToggleAccessor, PriorityOf(activation.IsFullyOpaque(ActualNumberOfChoices)), null, this);
            }

            foreach (var subject in subjects)
            {
                if (!subject.IsApplicable) continue;
                foreach (var property in subject.properties)
                {
                    if (!property.IsApplicable) continue;

                    // A property that has no opacity for any choice has no say: it is as if it was not there.
                    if (!property.HasAnyOpacity()) continue;

                    var path = PathOf(property, null);
                    property.Layers = new List<ControlLayer>(property.FoundComponents.Count);
                    var priority = PriorityOf(property.IsFullyOpaque(ActualNumberOfChoices));
                    foreach (var component in property.FoundComponents)
                    {
                        property.Layers.Add(_layered.Register(component, PathOf(property, component), priority, null, this));
                    }
                }
            }
        }

        private static ControlledAccessor[] PathOf(HVRVixxyPropertyBase property, Component component)
        {
            // A mesh region is one entry of the bool array of a BasisMeshRegionSelector component: regionVisible[index].
            if (property.KindMarker == HVRKindMarker.MeshRegionAccess)
            {
                var index = component != null && property.MeshRegionIndexOfComponent.TryGetValue(component, out var found) ? found : 0;
                return new[]
                {
                    new ControlledAccessor { type = ControlledAccessorType.Field, name = nameof(BasisMeshRegionSelector.regionVisible) },
                    new ControlledAccessor { type = ControlledAccessorType.Index, index = index },
                };
            }

            // A material swap writes renderer.materials[slot]: BasisLayeredControl gives the renderer its own instance of the material, and
            // puts back the shader properties that other layers set inside that slot.
            if (property.KindMarker == HVRKindMarker.MaterialSwapAccess)
            {
                return new[]
                {
                    new ControlledAccessor { type = ControlledAccessorType.Property, name = "materials" },
                    new ControlledAccessor { type = ControlledAccessorType.Index, index = property.MaterialIndex },
                };
            }
            return new[] { new ControlledAccessor { type = AccessorTypeOf(property.KindMarker), name = property.propertyName } };
        }

        private static ControlledAccessorType AccessorTypeOf(HVRKindMarker kind)
        {
            switch (kind)
            {
                case HVRKindMarker.AffectsMaterialPropertyBlock: return ControlledAccessorType.ShaderProperty; // No more MaterialPropertyBlock: the renderer's own material instances.
                case HVRKindMarker.BlendShape: return ControlledAccessorType.BlendShape;
                case HVRKindMarker.FieldAccess: return ControlledAccessorType.Field;
                case HVRKindMarker.PropertyAccess: return ControlledAccessorType.Property;
                default:
                    throw new ArgumentException("We tried to access an Undefined property, but Undefined properties are not supposed" +
                                                " to be valid if the property IsApplicable. This may be a programming error, did we" +
                                                " properly check that the property IsApplicable?");
            }
        }

        private void ReleaseAllLayers()
        {
            if (activations != null)
            {
                foreach (var activation in activations)
                {
                    if (activation == null) continue;
                    activation.Layer?.Release();
                    activation.Layer = null;
                }
            }
            if (subjects == null) return;
            foreach (var subject in subjects)
            {
                if (subject?.properties == null) continue;
                foreach (var property in subject.properties)
                {
                    if (property?.Layers == null) continue;
                    foreach (var layer in property.Layers) layer.Release();
                    property.Layers = null;
                }
            }
        }

        /// Asks this component to optimize itself by pruning unused arrays. Calling this will get rid of material references on choices that are
        /// hidden when the number of choices in a control has been reduced.
        public void OptimizePruneArrays()
        {
            FigureOutActualNumberOfChoices(out _, out var actualNumberOfChoices);

            foreach (var activation in activations)
            {
                if (activation.choices.Length != actualNumberOfChoices)
                {
                    Array.Resize(ref activation.choices, actualNumberOfChoices);
                }
                activation.EnsureOpacityCount(actualNumberOfChoices);
            }

            foreach (var subject in subjects)
            {
                foreach (var propertyBase in subject.properties)
                {
                    propertyBase.PruneArrays(actualNumberOfChoices);
                }
            }
        }

        private static readonly Dictionary<(Type, string), FieldInfo> FieldInfoCache = new();
        private static readonly Dictionary<(Type, string), PropertyInfo> PropertyInfoCache = new();

        public static FieldInfo GetFieldInfoOrNull(Type foundType, string propertyName)
        {
            var key = (foundType, propertyName);
            if (FieldInfoCache.TryGetValue(key, out var cached)) return cached;

            FieldInfo result = null;
            var fields = foundType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var fieldInfo in fields)
            {
                if (fieldInfo.Name == propertyName)
                {
                    result = fieldInfo;
                    break;
                }
            }

            FieldInfoCache[key] = result;
            return result;
        }

        public static PropertyInfo GetPropertyInfoOrNull(Type foundType, string propertyName)
        {
            var key = (foundType, propertyName);
            if (PropertyInfoCache.TryGetValue(key, out var cached)) return cached;

            PropertyInfo result = null;
            var typeProperties = foundType.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            foreach (var propertyInfo in typeProperties)
            {
                if (propertyInfo.Name == propertyName)
                {
                    result = propertyInfo;
                    break;
                }
            }

            PropertyInfoCache[key] = result;
            return result;
        }

        public float Min() => IsInitialized ? MinimumValue : choices.Select(control => control.value).Min();
        public float Max() => IsInitialized ? MaximumValue : choices.Select(control => control.value).Max();
    }

    internal enum HVRKindMarker
    {
        Undefined,
        AffectsMaterialPropertyBlock,
        BlendShape,
        FieldAccess,
        PropertyAccess,
        MaterialSwapAccess,
        MeshRegionAccess,
    }

    /// When baking properties, the user may have misconfigured the property, or the property configuration may not apply to a
    /// given targeted app. This enumeration describes the various errors that can happen, and it also serves as a comment in the
    /// code explaining why the property is not applicable.
    internal enum HVRVixxyPropertyBakeResult
    {
        WasNotEvaluated,
        Success,
        SubjectHasNoBakedObjects,
        TypeOfPropertyValueIsNotPermitted,
        TypeIsNotPermitted,
        TypeNotFound,
        InconsistentNumberOfChoices,
        NoObjectsHasThatComponent,
        MaterialPropertyBlockCanOnlyBeUsedOnRenderers,
        BlendShapeCanOnlyBeUsedOnSkinnedMeshRenderers,
        NoSkinnedMeshRendererHasThisBlendShape,
        NoFieldNorPropertyMatches,
        FieldAccessIsNotPermitted,
        PropertyAccessIsNotPermitted,
        MaterialSwapCanOnlyBeUsedOnRenderers,
        MaterialSwapCanOnlyBeUsedWithMaterialType,
        MaterialSwapIndexIsNotParseable,
        MaterialSwapIsOutOfBounds,
        MeshRegionCanOnlyBeUsedOnMeshRegionComponents,
        MeshRegionCanOnlyBeUsedWithBoolType,
        NoComponentHasThatMeshRegion,
    }

    internal enum HVRVixxySubjectsBakeResult
    {
        WasNotEvaluated,
        Success,
        NoBakedObjects,
        NoPropertyIsApplicable
    }

    internal enum HVRVixxyActivationBakeResult
    {
        WasNotEvaluated,
        Success,
        ComponentOrGameObjectIsMissing,
        TypeIsNotPermitted,
        CannotToggleRootGameObject,
    }
}
