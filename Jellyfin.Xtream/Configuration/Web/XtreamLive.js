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
    const freeContainer = view.querySelector("#FreeCategories");
    let freeCategories = [];

    const field = (label, value, onChange, multiline) => {
      const div = document.createElement('div');
      div.className = 'inputContainer';
      const caption = document.createElement('label');
      caption.className = 'inputLabel inputLabelUnfocused';
      caption.textContent = label;
      const input = document.createElement(multiline ? 'textarea' : 'input');
      input.className = multiline ? 'emby-textarea' : 'emby-input';
      if (multiline) {
        input.rows = 3;
      } else {
        input.type = 'text';
      }
      input.value = value ?? '';
      input.addEventListener('change', () => onChange(input.value));
      div.appendChild(caption);
      div.appendChild(input);
      return div;
    };

    const renderFree = () => {
      freeContainer.innerHTML = '';
      freeCategories.forEach((category, index) => {
        const box = document.createElement('div');
        box.className = 'paperList';
        box.style.padding = '1em';
        box.style.marginBottom = '1em';
        box.appendChild(field('Category name', category.Name, (v) => category.Name = v));
        box.appendChild(field('M3U playlist URLs (one per line)', category.Playlists, (v) => category.Playlists = v, true));
        box.appendChild(field('Playlist groups (comma separated, e.g. Kids, Sports; empty = all)', category.Groups, (v) => category.Groups = v));
        box.appendChild(field('Name keywords (comma separated, whole words; empty = all)', category.Keywords, (v) => category.Keywords = v));
        const remove = document.createElement('button');
        remove.type = 'button';
        remove.className = 'raised emby-button';
        remove.textContent = 'Remove category';
        remove.addEventListener('click', () => {
          freeCategories.splice(index, 1);
          renderFree();
        });
        box.appendChild(remove);
        freeContainer.appendChild(box);
      });
    };

    view.querySelector('#AddFreeCategory').addEventListener('click', () => {
      const nextId = freeCategories.reduce((max, c) => Math.max(max, c.Id), 1999999999) + 1;
      freeCategories.push({ Id: nextId, Name: 'FREE | NEW', Playlists: '', Groups: '', Keywords: '' });
      renderFree();
    });
    getConfig.then((config) => {
      visible.checked = config.IsCatchupVisible;
      restrictedCategories.value = config.RestrictedLiveTvCategories ?? '';
      restrictedTag.value = config.RestrictedTag ?? '';
      // An empty list means the built-in defaults; show them so they can be edited.
      const saved = config.FreeChannelCategories ?? [];
      const load = saved.length > 0 ? Promise.resolve(saved) : Xtream.fetchJson('Xtream/FreeChannelDefaults');
      load.then((categories) => {
        freeCategories = categories.map((c) => ({ ...c }));
        renderFree();
      });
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
          config.FreeChannelCategories = freeCategories;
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