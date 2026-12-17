using UnityEngine;
using UnityEngine.UI;

namespace Complete
{
    public class TankShooting : MonoBehaviour
    {
        public int m_PlayerNumber = 1;              // Used to identify the different players.
        public Rigidbody m_Shell;                   // Prefab of the shell.
        public Transform m_FireTransform;           // A child of the tank where the shells are spawned.
        public Slider m_AimSlider;                  // A child of the tank that displays the current launch force.
        public AudioSource m_ShootingAudio;         // Reference to the audio source used to play the shooting audio. NB: different to the movement audio source.
        public AudioClip m_ChargingClip;            // Audio that plays when each shot is charging up.
        public AudioClip m_FireClip;                // Audio that plays when each shot is fired.
        public float m_MinLaunchForce = 15f;        // The force given to the shell if the fire button is not held.
        public float m_MaxLaunchForce = 30f;        // The force given to the shell if the fire button is held for the max charge time.
        public float m_MaxChargeTime = 0.75f;       // How long the shell can charge for before it is fired at max force.
        public float m_CloseRange = 9f;             // Enemies nearer than this can't be shot over. Set to 0 to turn this off.


        private const float k_ShellHitRadius = 0.08f;   // Slightly under the shell's real radius, so a mere graze counts as a miss.


        private string m_FireButton;                // The input axis that is used for launching shells.
        private float m_CurrentLaunchForce;         // The force that will be given to the shell when the fire button is released.
        private float m_ChargeSpeed;                // How fast the launch force increases, based on the max charge time.
        private bool m_Fired;                       // Whether or not the shell has been launched with this button press.


        private void OnEnable()
        {
            // When the tank is turned on, reset the launch force and the UI
            m_CurrentLaunchForce = m_MinLaunchForce;
            m_AimSlider.value = m_MinLaunchForce;
        }


        private void Start ()
        {
            // The fire axis is based on the player number.
            m_FireButton = "Fire" + m_PlayerNumber;

            // The rate that the launch force charges up is the range of possible forces by the max charge time.
            m_ChargeSpeed = (m_MaxLaunchForce - m_MinLaunchForce) / m_MaxChargeTime;
        }


        private void Update ()
        {
            // Combine the keyboard button with this player's on-screen fire button.
            bool firePressed = Input.GetButtonDown (m_FireButton) || MobileControls.GetFireDown (m_PlayerNumber);
            bool fireHeld = Input.GetButton (m_FireButton) || MobileControls.GetFire (m_PlayerNumber);
            bool fireReleased = Input.GetButtonUp (m_FireButton) || MobileControls.GetFireUp (m_PlayerNumber);

            // The slider should have a default value of the minimum launch force.
            m_AimSlider.value = m_MinLaunchForce;

            // If the max force has been exceeded and the shell hasn't yet been launched...
            if (m_CurrentLaunchForce >= m_MaxLaunchForce && !m_Fired)
            {
                // ... use the max force and launch the shell.
                m_CurrentLaunchForce = m_MaxLaunchForce;
                Fire ();
            }
            // Otherwise, if the fire button has just started being pressed...
            else if (firePressed)
            {
                // ... reset the fired flag and reset the launch force.
                m_Fired = false;
                m_CurrentLaunchForce = m_MinLaunchForce;

                // Change the clip to the charging clip and start it playing.
                m_ShootingAudio.clip = m_ChargingClip;
                m_ShootingAudio.Play ();
            }
            // Otherwise, if the fire button is being held and the shell hasn't been launched yet...
            else if (fireHeld && !m_Fired)
            {
                // Increment the launch force and update the slider.
                m_CurrentLaunchForce += m_ChargeSpeed * Time.deltaTime;

                m_AimSlider.value = m_CurrentLaunchForce;
            }
            // Otherwise, if the fire button is released and the shell hasn't been launched yet...
            else if (fireReleased && !m_Fired)
            {
                // ... launch the shell.
                Fire ();
            }
        }


        private void Fire ()
        {
            // Set the fired flag so only Fire is only called once.
            m_Fired = true;

            // This is normally straight out of the barrel, but dips if an enemy is too close to hit that way.
            Vector3 velocity = CalculateLaunchVelocity (m_CurrentLaunchForce);

            // Create an instance of the shell and store a reference to it's rigidbody.
            Rigidbody shellInstance =
                Instantiate (m_Shell, m_FireTransform.position, Quaternion.LookRotation (velocity)) as Rigidbody;

            // Launch the shell.
            shellInstance.velocity = velocity;

            // Change the clip to the firing clip and play it.
            m_ShootingAudio.clip = m_FireClip;
            m_ShootingAudio.Play ();

            // Reset the launch force.  This is a precaution in case of missing button events.
            m_CurrentLaunchForce = m_MinLaunchForce;
        }


        // The barrel is tilted upwards and sits as high as the top of a tank, so a normal shot sails over
        // a nearby enemy. In that case only, lower the shot's angle onto them. The left/right direction
        // and the speed are never changed, so the player still has to line the shot up.
        public Vector3 CalculateLaunchVelocity (float launchForce)
        {
            Vector3 normalVelocity = launchForce * m_FireTransform.forward;
            Vector3 muzzle = m_FireTransform.position;
            Vector3 aimDirection = Vector3.ProjectOnPlane (m_FireTransform.forward, Vector3.up).normalized;

            Collider target = null;
            float targetDistance = m_CloseRange;

            TankShooting[] tanks = FindObjectsOfType<TankShooting> ();

            for (int i = 0; i < tanks.Length; i++)
            {
                if (tanks[i] == this)
                    continue;

                Collider candidate = tanks[i].GetComponent<Collider> ();

                if (!candidate)
                    continue;

                // How far ahead of the muzzle the enemy's centre is.
                Vector3 centre = candidate.bounds.center;
                float distance = Vector3.Dot (centre - muzzle, aimDirection);

                if (distance > targetDistance)
                    continue;

                // Is the barrel actually pointing at them? Checked level, from the middle of this tank,
                // so it still works when the barrel is poking into the enemy.
                Ray lineOfFire = new Ray (new Vector3 (transform.position.x, centre.y, transform.position.z), aimDirection);
                RaycastHit hit;

                if (!candidate.Raycast (lineOfFire, out hit, m_CloseRange + candidate.bounds.size.magnitude))
                    continue;

                target = candidate;
                targetDistance = distance;
            }

            // Nobody close ahead, or the normal arc already hits them.
            if (target == null || ArcHits (muzzle, normalVelocity, target, targetDistance))
                return normalVelocity;

            // Solve for the flatter of the two angles that carry a shell of this speed through the enemy's middle.
            float gravity = -Physics.gravity.y;
            float across = Mathf.Max (targetDistance, 0.5f);
            float up = target.bounds.center.y - muzzle.y;
            float speedSquared = launchForce * launchForce;
            float discriminant = speedSquared * speedSquared - gravity * (gravity * across * across + 2f * up * speedSquared);

            if (discriminant < 0f)
                return normalVelocity;

            float slope = (speedSquared - Mathf.Sqrt (discriminant)) / (gravity * across);

            return (aimDirection + Vector3.up * slope).normalized * launchForce;
        }


        // Follows the shell's path to see whether it would touch the target.
        private bool ArcHits (Vector3 start, Vector3 velocity, Collider target, float targetDistance)
        {
            float timeStep = 0.1f / velocity.magnitude;
            float endTime = (Mathf.Max (targetDistance, 0f) + target.bounds.size.magnitude) / velocity.magnitude * 1.5f;

            for (float time = 0f; time <= endTime; time += timeStep)
            {
                Vector3 point = start + velocity * time + Physics.gravity * (0.5f * time * time);

                if ((target.ClosestPoint (point) - point).sqrMagnitude <= k_ShellHitRadius * k_ShellHitRadius)
                    return true;
            }

            return false;
        }
    }
}