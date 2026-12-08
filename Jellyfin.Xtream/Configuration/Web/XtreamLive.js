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
    const tagsContainer = view.querySelector('#PluginTags');
    const renderTags = (restricted) => {
      tagsContainer.innerHTML = '';
      [restricted || 'xtream-restricted', 'xtream-regular', 'xtream-free'].forEach((tag) => {
        const chip = document.createElement('button');
        chip.type = 'button';
        chip.textContent = tag;
        chip.title = 'Copy';
        Object.assign(chip.style, {
          margin: '0.3em 0.4em 0 0', padding: '0.2em 0.6em', background: '#292929', color: 'inherit',
          border: '1px solid #444', borderRadius: '1em', cursor: 'pointer', font: 'inherit',
        });
        chip.onclick = () => {
          const done = () => Dashboard.alert(`Copied ${tag}`);
          if (navigator.clipboard && window.isSecureContext) {
            navigator.clipboard.writeText(tag).then(done, () => window.prompt('Copy the tag:', tag));
          } else {
            window.prompt('Copy the tag:', tag);
          }
        };
        tagsContainer.appendChild(chip);
      });
    };
    renderTags('');
    getConfig.then((config) => {
      renderTags(config.RestrictedTag);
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
          const select = document.createElement('select');
          select.className = 'access-select';
          for (const [value, label] of Object.entries(accessLabels)) {
            const opt = document.createElement('option');
            opt.value = value;
            opt.textContent = label;
            select.appendChild(opt);
          }
          select.value = entry.Access;
          select.onchange = () => entry.Access = select.value;
          td.appendChild(select);
          tr.appendChild(td);
          td = document.createElement('td');
          const remove = document.createElement('button');
          remove.type = 'button';
          remove.title = 'Remove';
          remove.className = 'paper-icon-button-light';
          const icon = document.createElement('span');
          icon.className = 'material-icons delete';
          icon.setAttribute('aria-hidden', 'true');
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
      if (!term) {
        Dashboard.alert('Type a user name first.');
        return;
      }
      const user = users.find((u) => u.Name.toLowerCase() === term);
      if (!user) {
        Dashboard.alert(`No user named "${search.value.trim()}".`);
        return;
      }
      if (selected.some((s) => s.UserId === user.UserId)) {
        Dashboard.alert(`${user.Name} is already in the list.`);
        search.value = '';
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
      renderPicker();
      renderSelected();
    }).catch((err) => {
      console.error('Xtream: failed to load users', err);
      empty.textContent = 'Could not load users. Reload the page to try again.';
      empty.style.display = '';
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
          return ApiClient.updatePluginConfiguration(pluginId, config).then((result) => {
            Dashboard.processPluginConfigurationUpdateResult(result);
          });
        }).catch((err) => {
          console.error('Xtream: save failed', err);
          Dashboard.hideLoadingMsg();
          Dashboard.alert('Saving failed. Check the server log.');
        });
        e.preventDefault();
        return false;
      };
    });
  }));
}
