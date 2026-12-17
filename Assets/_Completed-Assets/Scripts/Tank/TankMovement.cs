using UnityEngine;

namespace Complete
{
    public class TankMovement : MonoBehaviour
    {
        public int m_PlayerNumber = 1;              // Used to identify which tank belongs to which player.  This is set by this tank's manager.
        public float m_Speed = 12f;                 // How fast the tank moves forward and back.
        public float m_TurnSpeed = 180f;            // How fast the tank turns in degrees per second.
        public AudioSource m_MovementAudio;         // Reference to the audio source used to play engine sounds. NB: different to the shooting audio source.
        public AudioClip m_EngineIdling;            // Audio to play when the tank isn't moving.
        public AudioClip m_EngineDriving;           // Audio to play when the tank is moving.
		public float m_PitchRange = 0.2f;           // The amount by which the pitch of the engine noises can vary.
        public float m_DriveThreshold = 0.45f;      // A joystick pushed less than this far only turns the tank, which helps with aiming.
        public float m_FullSpeedThreshold = 0.85f;  // A joystick pushed this far or more drives at full speed.
        public float m_BlastSlowdown = 12f;         // How quickly the slide from an explosion dies away, in units per second per second.

        private string m_MovementAxisName;          // The name of the input axis for moving forward and back.
        private string m_TurnAxisName;              // The name of the input axis for turning.
        private Rigidbody m_Rigidbody;              // Reference used to move the tank.
        private float m_MovementInputValue;         // The current value of the movement input.
        private float m_TurnInputValue;             // The current value of the turn input.
        private float m_OriginalPitch;              // The pitch of the audio source at the start of the scene.
        private Vector3 m_DriveVelocity;            // The part of the tank's velocity that came from the player last physics step.
        private Vector3 m_BlastVelocity;            // The part that comes from being thrown by an explosion.
        private int m_StepsUntilBlast;              // Counts down until physics has applied an explosion's push.
        private ParticleSystem[] m_particleSystems; // References to all the particles systems used by the Tanks

        private void Awake ()
        {
            m_Rigidbody = GetComponent<Rigidbody> ();
        }


        private void OnEnable ()
        {
            // When the tank is turned on, make sure it's not kinematic.
            m_Rigidbody.isKinematic = false;

            // Forget any movement left over from the last round.
            m_Rigidbody.velocity = Vector3.zero;
            m_Rigidbody.angularVelocity = Vector3.zero;
            m_DriveVelocity = Vector3.zero;
            m_BlastVelocity = Vector3.zero;
            m_StepsUntilBlast = 0;

            // Also reset the input values.
            m_MovementInputValue = 0f;
            m_TurnInputValue = 0f;

            // We grab all the Particle systems child of that Tank to be able to Stop/Play them on Deactivate/Activate
            // It is needed because we move the Tank when spawning it, and if the Particle System is playing while we do that
            // it "think" it move from (0,0,0) to the spawn point, creating a huge trail of smoke
            m_particleSystems = GetComponentsInChildren<ParticleSystem>();
            for (int i = 0; i < m_particleSystems.Length; ++i)
            {
                m_particleSystems[i].Play();
            }
        }


        private void OnDisable ()
        {
            // When the tank is turned off, set it to kinematic so it stops moving.
            m_Rigidbody.isKinematic = true;

            // Stop all particle system so it "reset" it's position to the actual one instead of thinking we moved when spawning
            for(int i = 0; i < m_particleSystems.Length; ++i)
            {
                m_particleSystems[i].Stop();
            }
        }


        private void Start ()
        {
            // The axes names are based on player number.
            m_MovementAxisName = "Vertical" + m_PlayerNumber;
            m_TurnAxisName = "Horizontal" + m_PlayerNumber;

            // Store the original pitch of the audio source.
            m_OriginalPitch = m_MovementAudio.pitch;
        }


        private void Update ()
        {
            // Store the value of both input axes.
            m_MovementInputValue = Input.GetAxis (m_MovementAxisName);
            m_TurnInputValue = Input.GetAxis (m_TurnAxisName);

            // While this player is using the on-screen joystick, it takes over from the keyboard.
            ApplyJoystick ();

            EngineAudio ();
        }


        // The joystick points where the tank should go on screen, whichever way the tank is facing now.
        // This turns that into the same turn and drive values the keyboard produces.
        private void ApplyJoystick ()
        {
            Vector3 wanted = MobileControls.GetSteer (m_PlayerNumber);

            if (wanted == Vector3.zero)
                return;

            Vector3 facing = m_Rigidbody.rotation * Vector3.forward;
            float angle = Vector3.SignedAngle (facing, wanted, Vector3.up);

            // Turn the shorter way round, easing off on the last step so the tank stops exactly on target.
            m_TurnInputValue = Mathf.Clamp (angle / (m_TurnSpeed * Time.fixedDeltaTime), -1f, 1f);

            // Drive only as the tank comes round: not at all while it faces 90 degrees or more away.
            float throttle = Mathf.InverseLerp (m_DriveThreshold, m_FullSpeedThreshold, wanted.magnitude);
            m_MovementInputValue = throttle * Mathf.Clamp01 (Mathf.Cos (angle * Mathf.Deg2Rad));
        }


        private void EngineAudio ()
        {
            // If there is no input (the tank is stationary)...
            if (Mathf.Abs (m_MovementInputValue) < 0.1f && Mathf.Abs (m_TurnInputValue) < 0.1f)
            {
                // ... and if the audio source is currently playing the driving clip...
                if (m_MovementAudio.clip == m_EngineDriving)
                {
                    // ... change the clip to idling and play it.
                    m_MovementAudio.clip = m_EngineIdling;
                    m_MovementAudio.pitch = Random.Range (m_OriginalPitch - m_PitchRange, m_OriginalPitch + m_PitchRange);
                    m_MovementAudio.Play ();
                }
            }
            else
            {
                // Otherwise if the tank is moving and if the idling clip is currently playing...
                if (m_MovementAudio.clip == m_EngineIdling)
                {
                    // ... change the clip to driving and play.
                    m_MovementAudio.clip = m_EngineDriving;
                    m_MovementAudio.pitch = Random.Range(m_OriginalPitch - m_PitchRange, m_OriginalPitch + m_PitchRange);
                    m_MovementAudio.Play();
                }
            }
        }


        private void FixedUpdate ()
        {
            // Re-check the joystick against the tank's latest heading, so it doesn't turn past the target.
            ApplyJoystick ();

            // Adjust the rigidbodies position and orientation in FixedUpdate.
            Move ();
            Turn ();
        }


        // Called when an explosion pushes this tank, so that Move keeps the push instead of replacing it.
        public void ReceiveBlast ()
        {
            // The push reaches the velocity on the next physics step, so it can be read the step after.
            m_StepsUntilBlast = 2;
        }


        private void Move ()
        {
            if (m_StepsUntilBlast > 0 && --m_StepsUntilBlast == 0)
            {
                // Whatever the tank is doing beyond the player's driving is the explosion's doing.
                m_BlastVelocity = Vector3.ProjectOnPlane (m_Rigidbody.velocity - m_DriveVelocity, Vector3.up);
            }
            else
            {
                m_BlastVelocity = Vector3.MoveTowards (m_BlastVelocity, Vector3.zero, m_BlastSlowdown * Time.fixedDeltaTime);
            }

            m_DriveVelocity = m_Rigidbody.rotation * Vector3.forward * (m_MovementInputValue * m_Speed);

            // Drive by setting the velocity, so physics stops the tank at walls. (MovePosition would
            // place it a step further on every time, even inside a building.)
            m_Rigidbody.velocity = m_DriveVelocity + m_BlastVelocity;

            // Bumping into things shouldn't leave the tank spinning.
            m_Rigidbody.angularVelocity = Vector3.zero;
        }


        private void Turn ()
        {
            // Determine the number of degrees to be turned based on the input, speed and time between frames.
            float turn = m_TurnInputValue * m_TurnSpeed * Time.deltaTime;

            // Make this into a rotation in the y axis.
            Quaternion turnRotation = Quaternion.Euler (0f, turn, 0f);

            // Apply this rotation to the rigidbody's rotation.
            m_Rigidbody.MoveRotation (m_Rigidbody.rotation * turnRotation);
        }
    }
}