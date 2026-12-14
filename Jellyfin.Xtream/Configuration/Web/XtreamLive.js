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
      view.querySelector('#FreeDirectPlay').checked = config.FreeChannelsDirectPlay !== false;
      restrictedCategories.value = config.RestrictedLiveTvCategories ?? '';
      restrictedTag.value = config.RestrictedTag ?? '';
    });

    // Default for everyone: Free. Only "All" allows adult channels.
    const accessLabels = { All: 'All', Both: 'Regular & free', FreeOnly: 'Free', RegularOnly: 'Regular' };
    const userTable = view.querySelector('#UserAccess');
    const cellStyle = { padding: '0.35em 1em 0.35em 0', borderTop: '1px solid rgba(255, 255, 255, 0.1)', verticalAlign: 'middle' };
    Object.assign(userTable.parentElement.style, { borderCollapse: 'collapse', width: '100%', marginBottom: '0.5em' });
    // Scroll box around the table; the header stays in place while scrolling.
    const tableEl = userTable.parentElement;
    let scrollBox = tableEl.parentElement;
    if (!scrollBox.dataset.accessScroll) {
      scrollBox = document.createElement('div');
      scrollBox.dataset.accessScroll = '1';
      tableEl.parentElement.insertBefore(scrollBox, tableEl);
      scrollBox.appendChild(tableEl);
    }
    Object.assign(scrollBox.style, {
      overflowY: 'auto', scrollbarWidth: 'thin', scrollbarColor: '#555 transparent', marginBottom: '0.5em',
    });
    // Opaque header background for scrolling: the nearest painted background (Jellyfin paints an inner element).
    const isPainted = (c) => c && c !== 'transparent' && !/rgba\(.*,\s*0\)$/.test(c);
    let pageBackground = '#101010';
    for (let el = scrollBox; el; el = el.parentElement) {
      const bg = getComputedStyle(el).backgroundColor;
      if (isPainted(bg)) {
        pageBackground = bg;
        break;
      }
    }
    const maxRows = 5;
    const fitScroll = () => {
      const rowsShown = [...userTable.children].slice(0, maxRows);
      const header = tableEl.querySelector('thead');
      const measured = (header ? header.offsetHeight : 0) + rowsShown.reduce((h, r) => h + r.offsetHeight, 0);
      scrollBox.style.maxHeight = userTable.children.length > maxRows
        ? (measured > 0 ? `${measured}px` : '18em')
        : 'none';
    };
    tableEl.querySelectorAll('th').forEach((th, i) => {
      Object.assign(th.style, { position: 'sticky', top: '0', zIndex: '1', background: pageBackground });
      Object.assign(th.style, { textAlign: 'left', padding: '0.5em 1em 0.5em 0', width: i === 0 ? '100%' : 'auto' });
    });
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
      scrollBox.style.display = selected.length ? '' : 'none';
      selected
        .sort((a, b) => nameOf(a.UserId).localeCompare(nameOf(b.UserId)))
        .forEach((entry) => {
          const tr = document.createElement('tr');
          let td = document.createElement('td');
          td.textContent = nameOf(entry.UserId);
          Object.assign(td.style, cellStyle, { whiteSpace: 'nowrap' });
          tr.appendChild(td);
          td = document.createElement('td');
          Object.assign(td.style, cellStyle);
          const select = document.createElement('select');
          select.className = 'access-select';
          Object.assign(select.style, {
            minWidth: '12em', padding: '0.5em 0.7em', fontSize: 'inherit', fontFamily: 'inherit',
            background: '#292929', color: 'inherit', border: '1px solid #444', borderRadius: '0.2em', cursor: 'pointer',
          });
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
          Object.assign(td.style, cellStyle, { width: '0', textAlign: 'right' });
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
      fitScroll();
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
      selected.push({ UserId: user.UserId, Access: 'Both' });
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
        .map((e) => ({ UserId: norm(e.UserId), Access: e.Access === 'Both' && e.AllowAdult ? 'All' : e.Access }))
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
          config.FreeChannelsDirectPlay = view.querySelector('#FreeDirectPlay').checked;
          config.RestrictedLiveTvCategories = restrictedCategories.value;
          config.RestrictedTag = restrictedTag.value;
          // "All" is stored as Both + AllowAdult, which older plugin versions can still read.
          config.UserChannelAccess = selected.map((e) => e.Access === 'All'
            ? { UserId: e.UserId, Access: 'Both', AllowAdult: true }
            : { UserId: e.UserId, Access: e.Access, AllowAdult: false });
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
