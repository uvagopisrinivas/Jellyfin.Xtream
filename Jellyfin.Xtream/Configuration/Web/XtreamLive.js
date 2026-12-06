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
    getConfig.then((config) => {
      visible.checked = config.IsCatchupVisible;
      restrictedCategories.value = config.RestrictedLiveTvCategories ?? '';
      restrictedTag.value = config.RestrictedTag ?? '';
    });

    // Everyone gets free channels only; users listed here get Regular only or Both.
    const accessLabels = { RegularOnly: 'Regular only', Both: 'Both' };
    const userTable = view.querySelector('#UserAccess');
    const empty = view.querySelector('#UserAccessEmpty');
    const search = view.querySelector('#UserSearch');
    const names = view.querySelector('#UserNames');
    let users = [];
    let selected = [];
    const nameOf = (id) => (users.find((u) => u.UserId === id) || {}).Name || id;
    const available = () => users.filter((u) => !selected.some((s) => s.UserId === u.UserId));
    const renderPicker = () => {
      names.innerHTML = '';
      available().forEach((u) => {
        const opt = document.createElement('option');
        opt.value = u.Name;
        names.appendChild(opt);
      });
    };
    const renderSelected = () => {
      userTable.innerHTML = '';
      empty.style.display = selected.length ? 'none' : '';
      userTable.parentElement.style.display = selected.length ? '' : 'none';
      selected
        .sort((a, b) => nameOf(a.UserId).localeCompare(nameOf(b.UserId)))
        .forEach((entry) => {
          const tr = document.createElement('tr');
          let td = document.createElement('td');
          td.textContent = nameOf(entry.UserId);
          tr.appendChild(td);
          td = document.createElement('td');
          const container = document.createElement('div');
          container.className = 'selectContainer';
          const select = document.createElement('select', { is: 'emby-select' });
          select.setAttribute('is', 'emby-select');
          select.setAttribute('label', '');
          for (const [value, label] of Object.entries(accessLabels)) {
            const opt = document.createElement('option');
            opt.value = value;
            opt.textContent = label;
            select.appendChild(opt);
          }
          select.value = entry.Access;
          select.onchange = () => entry.Access = select.value;
          container.appendChild(select);
          td.appendChild(container);
          tr.appendChild(td);
          td = document.createElement('td');
          const remove = document.createElement('button');
          remove.type = 'button';
          remove.title = 'Remove';
          remove.className = 'paper-icon-button-light';
          const icon = document.createElement('span');
          icon.className = 'material-icons delete';
          icon.ariaHidden = true;
          remove.appendChild(icon);
          remove.onclick = () => {
            selected = selected.filter((s) => s !== entry);
            renderSelected();
            renderPicker();
          };
          td.appendChild(remove);
          tr.appendChild(td);
          userTable.appendChild(tr);
        });
    };
    const addUser = () => {
      const term = search.value.trim().toLowerCase();
      const user = available().find((u) => u.Name.toLowerCase() === term);
      if (!user) {
        Dashboard.alert(term ? 'No user with that name, or already added.' : 'Type a user name first.');
        return;
      }
      selected.push({ UserId: user.UserId, Access: 'RegularOnly' });
      search.value = '';
      renderSelected();
      renderPicker();
    };
    view.querySelector('#AddUser').onclick = addUser;
    search.onkeydown = (e) => {
      if (e.key === 'Enter') {
        e.preventDefault();
        addUser();
      }
    };
    userTable.innerHTML = '';
    Promise.all([getConfig, Xtream.fetchJson('Xtream/UserAccess')]).then(([config, list]) => {
      users = list;
      const known = new Set(users.map((u) => u.UserId));
      const norm = (id) => (id || '').replace(/-/g, '').toLowerCase();
      selected = (config.UserChannelAccess || [])
        .map((e) => ({ UserId: norm(e.UserId), Access: e.Access }))
        .filter((e) => known.has(e.UserId) && accessLabels[e.Access]);
      renderSelected();
      renderPicker();
    });

    const table = view.querySelector('#LiveContent');
    Xtream.populateCategoriesTable(
      table,
      () => getConfig.then((config) => config.LiveTv),
      () => Xtream.fetchJson('Xtream/LiveCategories'),
      (categoryId) => Xtream.fetchJson(`Xtream/LiveCategories/${categoryId}`),
    ).then((data) => {
      // onsubmit (not addEventListener) so a revisited page keeps one handler with the current data.
      view.querySelector('#XtreamLiveForm').onsubmit = (e) => {
        Dashboard.showLoadingMsg();
        ApiClient.getPluginConfiguration(pluginId).then((config) => {
          config.IsCatchupVisible = visible.checked;
          config.RestrictedLiveTvCategories = restrictedCategories.value;
          config.RestrictedTag = restrictedTag.value;
          config.UserChannelAccess = selected.map((e) => ({ UserId: e.UserId, Access: e.Access }));
          config.LiveTv = data;
          ApiClient.updatePluginConfiguration(pluginId, config).then((result) => {
            Dashboard.processPluginConfigurationUpdateResult(result);
          });
        });
        e.preventDefault();
        return false;
      };
    });
  }));
}
