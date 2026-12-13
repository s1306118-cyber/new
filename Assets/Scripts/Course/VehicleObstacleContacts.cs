using UnityEngine;

namespace DrivingClass
{
    // A VPP prefab may put the rigidbody on a child instead of the wrapper object.
    public class VehicleObstacleContacts : MonoBehaviour
    {
        public System.Action<Collider> Report;

        void OnCollisionEnter(Collision collision) { ReportSideContact(collision); }
        void OnCollisionStay(Collision collision) { ReportSideContact(collision); }

        void ReportSideContact(Collision collision)
        {
            for (int i = 0; i < collision.contactCount; i++)
            {
                var contact = collision.GetContact(i);
                if (Mathf.Abs(contact.normal.y) > 0.65f) continue;
                Report?.Invoke(contact.otherCollider);
            }
        }
    }

}
