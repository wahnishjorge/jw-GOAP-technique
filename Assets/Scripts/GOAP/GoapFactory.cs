using DependencyInjection;
using UnityEngine;

namespace GoapSystem
{
    // Provided to any [Inject] GoapFactory field by the DependencyInjection.Injector
    // in the scene (see Injector.Awake(), which scans for IDependencyProvider components).
    public class GoapFactory : MonoBehaviour, IDependencyProvider
    {
        [Provide] public GoapFactory ProvideFactory() => this;

        public IGoapPlanner CreatePlanner()
        {
            return new GoapPlanner();
        }
    }
}
