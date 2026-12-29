using MapMemo.Domain;
using MapMemo.Events;
using MapMemo.UI.Common;
using MapMemo.UI.Edit;
using MapMemo.UI.Menu;
using MapMemo.UI.Settings;
using UnityEngine;
using Zenject;

namespace MapMemo.Installers
{
    /// <summary>
    /// Zenject 用のインストーラ。Menu コンテキストに必要な MonoBehaviour を配置します。
    /// </summary>
    public class MenuInstaller : Installer
    {
        private static GameObject root;
        private static MapMemoSettingsController settingsController;

        /// <summary>
        /// Zenject コンテナへのバインディングを登録します。
        /// </summary>
        public override void InstallBindings()
        {
            Plugin.Log?.Info("MenuInstaller InstallBindings");
            // 設定メニューやModSettingでOKを押すとインストーラーが再度動作するため
            // MemoEditModalController、MemoPanelControllerにnullのコンポーネントのインスタンスが設定されてしまう
            // それを防ぐため、ここで明示的にインスタンスをクリアする
            MemoPanelController.Instance = null;
            MemoEditModalController.Instance = null;

            // 設定の OK でメニューを作り直すたびに GameObject を増やさないよう、最初の 1 回だけ作って使い回す
            if (root == null)
            {
                root = new GameObject("MapMemoSettingsViewInstaller");
                root.SetActive(true);
                Object.DontDestroyOnLoad(root); // シーン遷移で消えないようにする

                // マネージャコンポーネントのバインディング
                root.AddComponent<InputHistoryManager>();
                root.AddComponent<DictionaryManager>();
                root.AddComponent<InputKeyManager>();
                root.AddComponent<MemoSettingsManager>();
                root.AddComponent<BeatSaverManager>();
                root.AddComponent<ReweightUpdater>();
                // UI ヘルパーコンポーネントのバインディング
                root.AddComponent<UIHelper>();
                settingsController = Container.InstantiateComponent<MapMemoSettingsController>(root);
            }

            // イベントオブザーバーのバインディング
            Container.BindInterfacesAndSelfTo<ResultObserver>().AsSingle();
            // 設定画面コントローラーのバインディング（作り直しても同じものを使う）
            Container.BindInterfacesAndSelfTo<MapMemoSettingsController>()
                .FromInstance(settingsController)
                .AsSingle();
        }
    }

}