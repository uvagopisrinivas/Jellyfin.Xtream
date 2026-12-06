export default function (view) {
  view.addEventListener("viewshow", () => import(
    ApiClient.getUrl("web/ConfigurationPage", {
      name: "Xtream.js",
    })
  ).then((Xtream) => Xtream.default
  ).then((Xtream) => {
    const pluginId = Xtream.pluginConfig.UniqueId;
    Xtream.setTabs(1);

    const getConfig = ApiClient.getPluginConfiguration(pluginId);
    const visible = view.querySelector("#Visible");
    const restrictedCategories = view.querySelector("#RestrictedCategories");
    const restrictedTag = view.querySelector("#RestrictedTag");
    const freePlaylists = view.querySelector("#FreeChannelPlaylists");
    const freeCategoryName = view.querySelector("#FreeChannelCategoryName");
    const freeKeywords = view.querySelector("#FreeChannelKeywords");
    getConfig.then((config) => {
      visible.checked = config.IsCatchupVisible;
      restrictedCategories.value = config.RestrictedLiveTvCategories ?? '';
      restrictedTag.value = config.RestrictedTag ?? '';
      freePlaylists.value = config.FreeChannelPlaylists ?? '';
      freeCategoryName.value = config.FreeChannelCategoryName ?? '';
      freeKeywords.value = config.FreeChannelKeywords ?? '';
    });
    const table = view.querySelector('#LiveContent');
    Xtream.populateCategoriesTable(
      table,
      () => getConfig.then((config) => config.LiveTv),
      () => Xtream.fetchJson('Xtream/LiveCategories'),
      (categoryId) => Xtream.fetchJson(`Xtream/LiveCategories/${categoryId}`),
    ).then((data) => {
      view.querySelector('#XtreamLiveForm').addEventListener('submit', (e) => {
        Dashboard.showLoadingMsg();

        ApiClient.getPluginConfiguration(pluginId).then((config) => {
          config.IsCatchupVisible = visible.checked;
          config.RestrictedLiveTvCategories = restrictedCategories.value;
          config.RestrictedTag = restrictedTag.value;
          config.FreeChannelPlaylists = freePlaylists.value;
          config.FreeChannelCategoryName = freeCategoryName.value;
          config.FreeChannelKeywords = freeKeywords.value;
          config.LiveTv = data;
          ApiClient.updatePluginConfiguration(pluginId, config).then((result) => {
            Dashboard.processPluginConfigurationUpdateResult(result);
          });
        });

        e.preventDefault();
        return false;
      });
    });
  }));
}