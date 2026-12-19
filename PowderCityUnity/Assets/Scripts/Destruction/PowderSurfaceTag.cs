// PowderSurfaceTag —— 挂在可破坏表面的碰撞体上，声明它是什么材质
using UnityEngine;

namespace PowderCity
{
    public class PowderSurfaceTag : MonoBehaviour
    {
        public PowderMaterial material = PowderMaterial.Concrete;
    }
}
