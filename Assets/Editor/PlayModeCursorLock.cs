using UnityEditor;
using UnityEngine;

// Play 期间把鼠标锁在 Game 视图中心并隐藏；Esc 由编辑器自己解锁，切出去再切回来会补锁。
// 只在编辑器生效：本文件在 Assets/Editor/ 下，不会进构建。
[InitializeOnLoad]
public static class PlayModeCursorLock
{
    static PlayModeCursorLock()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.focusChanged += OnFocusChanged;
    }

    // 进 Play 就锁，出 Play 必须还原，否则编辑器里鼠标也是隐形的。
    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            Lock();
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            Unlock();
        }
    }

    // 切出去再切回来补锁。按 Esc 时编辑器自己会解锁光标，这里不抢那个时机。
    private static void OnFocusChanged(bool focused)
    {
        if (focused && EditorApplication.isPlaying)
        {
            Lock();
        }
    }

    private static void Lock()
    {
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private static void Unlock()
    {
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}