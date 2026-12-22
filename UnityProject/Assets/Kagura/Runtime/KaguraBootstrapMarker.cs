using UnityEngine;

namespace Kagura
{
    /// <summary>
    /// T01 smoke-test marker. Logs once when Play Mode starts so batch tests and
    /// MCP console reads can confirm that runtime code compiled and executed.
    /// Will be superseded by the scene controller in T04.
    /// </summary>
    public sealed class KaguraBootstrapMarker : MonoBehaviour
    {
        public const string PlayMessage = "[KAGURA] T01 bootstrap: Play Mode running";

        public int FramesSeen { get; private set; }

        private void Start()
        {
            Debug.Log(PlayMessage);
        }

        private void Update()
        {
            FramesSeen++;
        }
    }
}
