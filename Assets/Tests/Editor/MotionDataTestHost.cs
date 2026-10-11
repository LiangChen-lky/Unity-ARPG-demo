using UnityEngine;

// 测试专用宿主：AnimationMotionData 的字段私有，只能借一个 ScriptableObject 用 SerializedObject 写入。
public class MotionDataTestHost : ScriptableObject
{
    [SerializeField] private AnimationMotionData motionData = new AnimationMotionData();

    public AnimationMotionData MotionData => motionData;
}
