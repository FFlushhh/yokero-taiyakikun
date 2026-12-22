using UnityEngine;

/// <summary>
/// デスクトップ版のゲーム描画解像度を1920×1080に設定する。
/// </summary>
public sealed class FixedGameResolution : MonoBehaviour
{
    private const int ScreenWidth = 1920;
    private const int ScreenHeight = 1080;

    private void Awake()
    {
#if UNITY_STANDALONE && !UNITY_EDITOR
        // 復帰準備中の再設定で表示モードが切り替わるのを避ける。
        if (TitleScenePreloader.Pending && gameObject.scene.name == "TitleScene" &&
            Screen.width == ScreenWidth && Screen.height == ScreenHeight &&
            Screen.fullScreenMode == FullScreenMode.FullScreenWindow)
        {
            return;
        }
        Screen.SetResolution(
            ScreenWidth,
            ScreenHeight,
            FullScreenMode.FullScreenWindow
        );
#endif
    }
}