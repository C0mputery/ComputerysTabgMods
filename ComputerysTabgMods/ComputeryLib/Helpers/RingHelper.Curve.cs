using UnityEngine;

namespace ComputeryLib.Helpers;

public static partial class RingHelper {
    private static float InverseCurve(AnimationCurve curve, float value) {
        float low = 0f;
        float high = 1f;
        for (int i = 0; i < 20; i++) {
            float middle = (low + high) * 0.5f;
            if (curve.Evaluate(middle) < value) { low = middle; }
            else { high = middle; }
        }
        return (low + high) * 0.5f;
    }
}
