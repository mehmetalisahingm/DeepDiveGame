using System.Collections.Generic;
using DeepDive.Core.Contracts;
using DeepDive.Economy;
using DeepDive.Network;
using DeepDive.Trip;
using DeepDive.World;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace DeepDive.Composition
{
    [DefaultExecutionOrder(300)]
    public sealed class OceanPresentation : MonoBehaviour
    {
        public static OceanPresentation Active {get;private set;}
        public bool IsReady=>surface!=null && sky!=null;
        public float SurfaceY {get;private set;}=8;
        public float VisualTime {get;private set;}
        public float Wind {get;private set;}
        public bool ReflectionReady=>reflectionTarget!=null && reflectionValid;
        public Mesh SurfaceMesh=>mesh;
#if UNITY_EDITOR
        public static bool SuppressForPreview;
        public float PreviewTime=-1,PreviewWind=-1;
#endif
        private Mesh mesh;
        private GameObject surface;
        private Material water,sky,particleMaterial,seabed;
        private readonly Dictionary<Renderer,Material[]> originalBeds=new Dictionary<Renderer,Material[]>();
        private Material originalSky;
        private ParticleSystem motes;
        private Camera reflectionCamera,ownerCamera;
        private RenderTexture reflectionTarget;
        private bool reflecting,reflectionValid;
        private float nextReflection,nextActors;
        private readonly Dictionary<Renderer,bool> originalSurfaces=new Dictionary<Renderer,bool>();
        private readonly Dictionary<ulong,Vector3> playerPrevious=new Dictionary<ulong,Vector3>();
        private readonly Vector4[] actors=new Vector4[8],velocities=new Vector4[8];

        private float actorAt;
        private NetworkPlayer owner;
        private WaterField contactWater;
        private ParticleSystem contactParticles, breathBubbles;
        private AudioClip contactClip, underwaterClip;
        private AudioSource underwaterAudio;
        private AudioLowPassFilter ownerLowPass;
        private float underwaterMix;
        private sealed class ContactState
        {
            public NetworkPlayer Player;
            public LocomotionMode Mode;
            public Vector3 Position;
            public float LastContact = -100f, NextBubble;
            public AudioSource Source;
        }
        private readonly Dictionary<ulong, ContactState> contacts = new Dictionary<ulong, ContactState>();
        private readonly List<ulong> expiredContacts = new List<ulong>();
        private readonly HashSet<ulong> seenContacts = new HashSet<ulong>();

        private void OnEnable()=>Initialize();
        public void Initialize()
        {
            if(IsReady)return;
            var source=Resources.Load<Material>("OceanSurface");var skySource=Resources.Load<Material>("OceanSky");
            if(source==null||skySource==null)return;
            Active=this;originalSky=RenderSettings.skybox;
            water=new Material(source){name="Live ocean"};sky=new Material(skySource){name="Live coastal sky"};
            var volume=FindFirstObjectByType<SwimVolume>();
            if(volume!=null)SurfaceY=volume.GetComponent<Collider>().bounds.max.y;
            foreach(var name in new[]{"WaterSurface","WaterSurface_North"})
            {
                var old=GameObject.Find(name)?.GetComponent<Renderer>();
                if(old!=null){originalSurfaces[old]=old.enabled;old.enabled=false;}
            }
            surface=new GameObject("Ocean_VisualSurface"){hideFlags=HideFlags.DontSave};
            surface.transform.SetParent(transform,false);surface.transform.position=new Vector3(0,SurfaceY,25);
            mesh=OceanVisualMath.BuildSurface();surface.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=surface.AddComponent<MeshRenderer>();renderer.sharedMaterial=water;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            var bedSource=Resources.Load<Material>("OceanSeabed");
            if(bedSource!=null)
            {
                seabed=new Material(bedSource);
                foreach(var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    if(r.name=="SeaFloor" || r.name.StartsWith("Wall_") || r.name=="Reef_Shelf" ||
                        r.name=="Reef_DropOff" || r.name=="Deep_DropOff" || r.name=="Deep_Basin" || r.name.StartsWith("Reef_Head_") || r.name.StartsWith("Seabed_"))
                    {originalBeds[r]=r.sharedMaterials;r.sharedMaterial=seabed;}
            }
            RenderSettings.skybox=sky;
            Shader.SetGlobalFloat("_OceanSurfaceY",SurfaceY);Shader.SetGlobalFloat("_OceanReflectionValid",0);
            CreateMotes();
            if (Application.isPlaying && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                InitializeContacts();
        }

        public void ConfigureCamera(Camera camera,float daylight,bool windy)
        {
            if(!IsReady || camera==null || camera.cameraType==CameraType.Reflection)return;
            Wind=windy?1:.25f;
            var manager=NetworkManager.Singleton;
            VisualTime=manager!=null && manager.IsListening?(float)manager.ServerTime.Time:Time.unscaledTime;
#if UNITY_EDITOR
            if(PreviewTime>=0)VisualTime=PreviewTime;
            if(PreviewWind>=0)Wind=PreviewWind;
#endif
            Shader.SetGlobalFloat("_OceanTime",VisualTime);Shader.SetGlobalFloat("_OceanWind",Wind);
            Shader.SetGlobalFloat("_OceanDaylight",daylight);Shader.SetGlobalFloat("_OceanSurfaceY",SurfaceY);
            var sun=RenderSettings.sun;
            Shader.SetGlobalVector("_OceanSunDirection",sun!=null?-sun.transform.forward:Vector3.up);
            Shader.SetGlobalVector("_OceanSunColor",sun!=null?(Vector4)(sun.color.linear*sun.intensity):Vector4.one);
            camera.farClipPlane=Mathf.Max(camera.farClipPlane,2000);
        }

        private void LateUpdate()
        {
            if(!IsReady)return;
            if(owner==null || !owner.IsSpawned)
            {
                owner=null; ownerCamera=null;
                foreach(var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))if(p.IsSpawned&&p.IsOwner){owner=p;break;}
            }
            if(owner!=null)ownerCamera=owner.GetComponentInChildren<Camera>(true);
            if(ownerCamera==null){ResetOwnerAudio();return;}
            var atmosphere=GetComponent<CoastalAtmosphere>();if(atmosphere!=null)atmosphere.ApplyTo(ownerCamera);
            var position=ownerCamera.transform.position;
            UpdateOwnerAudio(position);
            if(motes!=null)
            {
                motes.transform.position=position+ownerCamera.transform.forward*5;
                if(position.y<SurfaceY-.2f){if(!motes.isPlaying)motes.Play();}
                else if(motes.isPlaying)motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if(Time.unscaledTime>=nextActors){UpdateActors();nextActors=Time.unscaledTime+.1f;}
            if(SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null && position.y>SurfaceY+.05f && Time.unscaledTime>=nextReflection)
            {RenderReflection(ownerCamera);nextReflection=Time.unscaledTime+.083f;}
        }

        private void UpdateActors()
        {
            var now=Time.unscaledTime;var dt=Mathf.Max(.05f,now-actorAt);actorAt=now;var count=0;
            seenContacts.Clear();
            foreach(var p in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))
            {
                if(!p.IsSpawned)continue;var pos=p.transform.position;
                seenContacts.Add(p.OwnerClientId);
                UpdateContact(p, now);
                p.SetVisualWaterSurface(SurfaceY);
                var velocity=playerPrevious.TryGetValue(p.OwnerClientId,out var old)?(pos-old)/dt:Vector3.zero;
                playerPrevious[p.OwnerClientId]=pos;
                if(p.Seated.Value || p.Passive.Value || pos.y<SurfaceY-2.2f || pos.y>SurfaceY+.1f || count>=7)continue;
                actors[count]=new Vector4(pos.x,pos.z,.45f,Mathf.Clamp01(velocity.magnitude*.3f));
                velocities[count++]=new Vector4(velocity.x,velocity.z,0,0);
            }
            expiredContacts.Clear();
            foreach(var entry in contacts)if(!seenContacts.Contains(entry.Key))expiredContacts.Add(entry.Key);
            foreach(var id in expiredContacts)
            {
                if(contacts[id].Source!=null)Release(contacts[id].Source.gameObject);
                contacts.Remove(id);playerPrevious.Remove(id);
            }
            var trip=owner!=null?owner.GetComponent<BoatTripPlayerSync>():null;
            if(trip!=null && trip.IsSpawned && trip.BoatVisible.Value &&
                Mathf.Abs(trip.BoatWorldPosition.Value.y-SurfaceY)<2 && count<8 &&
                OceanVisualMath.TryBoatWake((BoatHullKind)trip.HullKind.Value,
                    (BoatTripPhase)trip.Phase.Value, trip.BoatPlanarVelocity.Value, out var profile))
            {
                var pos=trip.BoatWorldPosition.Value;var velocity=trip.BoatPlanarVelocity.Value;
                actors[count]=new Vector4(pos.x,pos.z,profile.x,profile.z);
                velocities[count++]=new Vector4(velocity.x,velocity.z,1,profile.y);
            }
            Shader.SetGlobalVectorArray("_OceanActors",actors);Shader.SetGlobalVectorArray("_OceanVelocities",velocities);
            Shader.SetGlobalInt("_OceanActorCount",count);
        }

        private bool TryContactSurface(Vector3 point, out float height)
        {
            height = 0f;
            if (contactWater == null) contactWater = FindFirstObjectByType<WaterField>();
            if (contactWater == null) return false;
            var found = false;
            foreach (var body in contactWater.Bodies)
                if (body.SignedInset(point.x, point.z) >= 0f && (!found || body.SurfaceY > height))
                { height = body.SurfaceY; found = true; }
            return found;
        }

        private void InitializeContacts()
        {
            if (particleMaterial != null)
            {
                contactParticles = CreateContactEmitter("Ocean_ContactSplash", .65f, .055f, 96, 1.25f);
                breathBubbles = CreateContactEmitter("Ocean_DiverBubbles", 1.3f, .035f, 96, -.08f);
            }
            // Original, deliberately modest synthesized placeholders; no external audio license.
            contactClip = MakeWaterSound("WaterContact", .28f, false);
            underwaterClip = MakeWaterSound("UnderwaterBed", 2f, true);
            underwaterAudio = gameObject.AddComponent<AudioSource>();
            underwaterAudio.playOnAwake = false;
            underwaterAudio.loop = true;
            underwaterAudio.spatialBlend = 0f;
            underwaterAudio.clip = underwaterClip;
            underwaterAudio.volume = 0f;
        }

        private ParticleSystem CreateContactEmitter(string label, float lifetime, float size, int capacity, float gravity)
        {
            var go = new GameObject(label) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(transform, false);
            var particles = go.AddComponent<ParticleSystem>();
            var main = particles.main;
            main.playOnAwake = false; main.loop = true; main.startLifetime = lifetime;
            main.startSpeed = 0f; main.startSize = size; main.maxParticles = capacity;
            main.gravityModifier = gravity; main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = particles.emission; emission.enabled = false;
            var renderer = particles.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = particleMaterial; renderer.shadowCastingMode = ShadowCastingMode.Off;
            particles.Play(); // emission disabled; only explicit bounded bursts are produced
            return particles;
        }

        private static AudioClip MakeWaterSound(string label, float seconds, bool bed)
        {
            const int rate = 22050;
            var samples = new float[Mathf.RoundToInt(rate * seconds)];
            var random = new System.Random(bed ? 351 : 352);
            var filtered = 0f;
            for (var i = 0; i < samples.Length; i++)
            {
                var t = i / (float)rate;
                filtered = Mathf.Lerp(filtered, (float)(random.NextDouble() * 2 - 1), bed ? .025f : .27f);
                var envelope = bed ? Mathf.Pow(Mathf.Sin(Mathf.PI * i / samples.Length), 2f) :
                    Mathf.Min(1f, t * 100f) * Mathf.Exp(-t * 17f);
                samples[i] = filtered * envelope * .65f;
            }
            var clip = AudioClip.Create(label, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private void UpdateContact(NetworkPlayer player, float now)
        {
            if (contactClip == null) return;
            var position = player.transform.position;
            var mode = player.CurrentLocomotion;
            if (!contacts.TryGetValue(player.OwnerClientId, out var state) || state.Player != player)
            {
                if (state != null && state.Source != null) Release(state.Source.gameObject);
                contacts[player.OwnerClientId] = new ContactState { Player = player, Mode = mode, Position = position };
                return;
            }
            var inWater = TryContactSurface(position, out var surfaceHeight);
            var oldInWater = TryContactSurface(state.Position, out var previousHeight);
            if ((inWater || oldInWater) && OceanVisualMath.TryWaterContact(state.Mode, mode,
                    Vector3.Distance(position, state.Position), now - state.LastContact, out var entering))
            {
                state.LastContact = now;
                var point = entering ? position : state.Position;
                point.y = (inWater ? surfaceHeight : previousHeight) + .015f;
                if (contactParticles != null)
                {
                    for (var i = 0; i < OceanVisualMath.ContactParticleCount(Wind); i++)
                    {
                        var angle = i * 2.39996f;
                        var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                        var emit = new ParticleSystem.EmitParams
                        {
                            position = point + direction * .15f,
                            velocity = direction * (.45f + Wind * .5f) + Vector3.up * (1.1f + Wind * .5f)
                        };
                        contactParticles.Emit(emit, 1);
                    }
                }
                if (state.Source == null)
                {
                    var go = new GameObject("Ocean_DiverContactAudio") { hideFlags = HideFlags.DontSave };
                    go.transform.SetParent(transform, false);
                    state.Source = go.AddComponent<AudioSource>();
                    state.Source.playOnAwake = false; state.Source.spatialBlend = 1f;
                    state.Source.minDistance = 1f; state.Source.maxDistance = 12f;
                    state.Source.rolloffMode = AudioRolloffMode.Linear;
                }
                state.Source.transform.position = point;
                state.Source.PlayOneShot(contactClip, entering ? .65f : .4f);
            }
            if (inWater && mode == LocomotionMode.Underwater && breathBubbles != null &&
                position.y + 1.55f < surfaceHeight - .25f && now >= state.NextBubble)
            {
                state.NextBubble = now + .85f;
                var eye = player.RecordingEyePosition;
                for (var i = 0; i < 3; i++)
                    breathBubbles.Emit(new ParticleSystem.EmitParams
                    {
                        position = eye + player.transform.forward * .35f + player.transform.right * ((i - 1) * .035f),
                        velocity = Vector3.up * (.25f + .06f * i)
                    }, 1);
            }
            state.Mode = mode;
            state.Position = position;
        }

        private void UpdateOwnerAudio(Vector3 position)
        {
            if (underwaterAudio == null) return;
            var inside = TryContactSurface(position, out var surfaceHeight);
            var target = OceanVisualMath.UnderwaterAudioMix(position.y, surfaceHeight, inside);
            underwaterMix = Mathf.MoveTowards(underwaterMix, target, Time.unscaledDeltaTime * 3f);
            underwaterAudio.volume = underwaterMix * .23f;
            if (underwaterMix > .001f && !underwaterAudio.isPlaying) underwaterAudio.Play();
            if (underwaterMix <= .001f && underwaterAudio.isPlaying) underwaterAudio.Stop();
            // The owner-only low-pass is ours; don't modify pre-existing authored filters.
            if (ownerLowPass != null && ownerLowPass.gameObject != ownerCamera.gameObject)
            { Release(ownerLowPass); ownerLowPass = null; }
            if (underwaterMix > .001f && ownerLowPass == null &&
                ownerCamera.GetComponent<AudioListener>() != null &&
                ownerCamera.GetComponent<AudioLowPassFilter>() == null)
            {
                ownerLowPass = ownerCamera.gameObject.AddComponent<AudioLowPassFilter>();
                ownerLowPass.lowpassResonanceQ = 1f;
            }
            if (ownerLowPass != null)
            {
                ownerLowPass.cutoffFrequency = Mathf.Lerp(22000f, 900f, underwaterMix);
                ownerLowPass.enabled = underwaterMix > .001f;
            }
        }

        private void ResetOwnerAudio()
        {
            underwaterMix = 0f;
            if (underwaterAudio != null) underwaterAudio.Stop();
            if (ownerLowPass != null) { ownerLowPass.enabled = false; Release(ownerLowPass); ownerLowPass = null; }
        }

        public void RenderReflection(Camera source)
        {
            if(reflecting || !IsReady || source==null || source.transform.position.y<=SurfaceY)return;
            reflecting=true;var culling=GL.invertCulling;
            var hidden=new Dictionary<Renderer,bool>();var surfaceRenderer=surface.GetComponent<Renderer>();
            try
            {
                if(reflectionCamera==null)
                {
                    var go=new GameObject("Ocean_ReflectionCamera"){hideFlags=HideFlags.HideAndDontSave};
                    reflectionCamera=go.AddComponent<Camera>();reflectionCamera.enabled=false;
                    reflectionTarget=new RenderTexture(768,432,24,RenderTextureFormat.ARGBHalf){name="Ocean planar reflection",hideFlags=HideFlags.DontSave};
                    reflectionTarget.Create();
                }
                reflectionCamera.CopyFrom(source);reflectionCamera.enabled=false;reflectionCamera.cameraType=CameraType.Reflection;
                reflectionCamera.targetTexture=reflectionTarget;reflectionCamera.allowMSAA=false;
                var mirror=Matrix4x4.identity;mirror.m11=-1;mirror.m13=2*SurfaceY;
                reflectionCamera.worldToCameraMatrix=source.worldToCameraMatrix*mirror;
                var pos=source.transform.position;reflectionCamera.transform.position=new Vector3(pos.x,2*SurfaceY-pos.y,pos.z);
                var plane=new Vector4(0,1,0,-SurfaceY-.03f);
                var clip=reflectionCamera.worldToCameraMatrix.inverse.transpose*plane;
                reflectionCamera.projectionMatrix=source.projectionMatrix;
                reflectionCamera.projectionMatrix=reflectionCamera.CalculateObliqueMatrix(clip);
                foreach(var r in source.GetComponentsInChildren<Renderer>(true)){hidden[r]=r.forceRenderingOff;r.forceRenderingOff=true;}
                surfaceRenderer.forceRenderingOff=true;GL.invertCulling=true;
                RenderPipeline.SubmitRenderRequest(reflectionCamera,new RenderPipeline.StandardRequest{destination=reflectionTarget});
                Shader.SetGlobalMatrix("_OceanReflectionVP",GL.GetGPUProjectionMatrix(reflectionCamera.projectionMatrix,true)*reflectionCamera.worldToCameraMatrix);
                Shader.SetGlobalTexture("_OceanReflection",reflectionTarget);reflectionValid=true;
                Shader.SetGlobalFloat("_OceanReflectionValid",1);
            }
            finally
            {
                GL.invertCulling=culling;surfaceRenderer.forceRenderingOff=false;
                foreach(var item in hidden)if(item.Key!=null)item.Key.forceRenderingOff=item.Value;
                reflecting=false;
            }
        }

        private void CreateMotes()
        {
            var source=Resources.Load<Material>("OceanParticles");if(source==null)return;
            particleMaterial=new Material(source);
            var go=new GameObject("Ocean_SuspendedMotes"){hideFlags=HideFlags.DontSave};go.transform.SetParent(transform,false);
            motes=go.AddComponent<ParticleSystem>();var main=motes.main;
            main.playOnAwake=false;main.startLifetime=12;main.startSpeed=.025f;main.startSize=new ParticleSystem.MinMaxCurve(.012f,.035f);
            main.maxParticles=300;main.simulationSpace=ParticleSystemSimulationSpace.World;
            var emission=motes.emission;emission.rateOverTime=18;
            var shape=motes.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(14,10,16);
            var renderer=motes.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=particleMaterial;
            renderer.shadowCastingMode=ShadowCastingMode.Off;motes.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        private static void Release(Object obj){if(obj==null)return;if(Application.isPlaying)Destroy(obj);else DestroyImmediate(obj);}
        private void OnDisable()
        {
            foreach(var player in FindObjectsByType<NetworkPlayer>(FindObjectsSortMode.None))player.SetVisualWaterSurface(float.NaN);
            foreach(var item in originalSurfaces)if(item.Key!=null)item.Key.enabled=item.Value;originalSurfaces.Clear();
            foreach(var item in originalBeds)if(item.Key!=null)item.Key.sharedMaterials=item.Value;originalBeds.Clear();
            if(RenderSettings.skybox==sky)RenderSettings.skybox=originalSky;
            if(reflectionTarget!=null)reflectionTarget.Release();
            Release(reflectionTarget);if(reflectionCamera!=null)Release(reflectionCamera.gameObject);
            ResetOwnerAudio();
            foreach(var state in contacts.Values)if(state.Source!=null)Release(state.Source.gameObject);
            contacts.Clear();playerPrevious.Clear();seenContacts.Clear();expiredContacts.Clear();
            if(contactParticles!=null)Release(contactParticles.gameObject);
            if(breathBubbles!=null)Release(breathBubbles.gameObject);
            Release(underwaterAudio);Release(contactClip);Release(underwaterClip);
            contactParticles=null;breathBubbles=null;underwaterAudio=null;contactClip=null;underwaterClip=null;contactWater=null;
            if(motes!=null)Release(motes.gameObject);Release(particleMaterial);Release(seabed);Release(surface);Release(mesh);Release(water);Release(sky);
            surface=null;sky=null;reflectionValid=false;
            if(Active==this)Active=null;
            Shader.SetGlobalFloat("_OceanReflectionValid",0);Shader.SetGlobalInt("_OceanActorCount",0);
        }
    }
}
