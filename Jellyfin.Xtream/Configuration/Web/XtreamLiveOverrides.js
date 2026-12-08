export default function (view) {
  const createChannelRow = (channel, overrides) => {
    const tr = document.createElement('tr');
    tr.dataset['channelId'] = channel.Id;

    let td = document.createElement('td');
    const number = document.createElement('input');
    number.type = 'number';
    number.setAttribute('is', 'emby-input');
    number.placeholder = channel.Number;
    number.value = overrides.Number ?? '';
    number.onchange = () => number.value ?
      overrides.Number = parseInt(number.value) :
      delete overrides.Number;
    td.appendChild(number);
    tr.appendChild(td);

    td = document.createElement('td');
    const name = document.createElement('input');
    name.type = 'text';
    name.setAttribute('is', 'emby-input');
    name.placeholder = channel.Name;
    name.value = overrides.Name ?? '';
    name.onchange = () => name.value ?
      overrides.Name = name.value :
      delete overrides.Name;
    td.appendChild(name);
    tr.appendChild(td);

    td = document.createElement('td');
    const image = document.createElement('input');
    image.type = 'text';
    image.setAttribute('is', 'emby-input');
    image.placeholder = channel.LogoUrl;
    image.value = overrides.LogoUrl ?? '';
    image.onchange = () => image.value ?
      overrides.LogoUrl = image.value :
      delete overrides.LogoUrl;
    td.appendChild(image);
    tr.appendChild(td);

    return tr;
  };

  view.addEventListener("viewshow", () => import(
    ApiClient.getUrl("web/ConfigurationPage", {
      name: "Xtream.js",
    })
  ).then((Xtream) => Xtream.default
  ).then((Xtream) => {
    const pluginId = Xtream.pluginConfig.UniqueId;
    Xtream.setTabs(2);

    const getConfig = ApiClient.getPluginConfiguration(pluginId);
    const table = view.querySelector('#LiveChannels');
    Dashboard.showLoadingMsg();
    Promise.all([
      getConfig.then((config) => config.LiveTvOverrides),
      Xtream.fetchJson('Xtream/LiveTv'),
    ]).then(([saved, channels]) => {
      const data = saved ?? {};
      table.innerHTML = '';
      const rows = [];
      for (const channel of channels) {
        data[channel.Id] ??= {};
        const row = createChannelRow(channel, data[channel.Id]);
        rows.push({ row, channel, overrides: data[channel.Id] });
        table.appendChild(row);
      }
      Dashboard.hideLoadingMsg();

      // Sort by the value shown: the override when one is set, otherwise the original.
      const headers = view.querySelectorAll('.sort-header');
      let sortKey = null;
      let ascending = true;
      const value = (r, key) => r.overrides[key] ?? r.channel[key];
      const byName = (a, b) => String(value(a, 'Name') ?? '').localeCompare(String(value(b, 'Name') ?? ''), undefined, { sensitivity: 'base', numeric: true });
      // Missing or non-numeric numbers sort last (Number(null) would be 0).
      const numberOf = (r) => {
        const v = value(r, 'Number');
        const n = v === null || v === undefined || v === '' ? NaN : Number(v);
        return Number.isFinite(n) ? n : Number.MAX_SAFE_INTEGER;
      };
      const byNumber = (a, b) => (numberOf(a) - numberOf(b)) || byName(a, b);
      headers.forEach((header) => {
        // Look like the plain "Logo" header next to them; inline so a cached stylesheet cannot override it.
        Object.assign(header.style, {
          background: 'none', border: 'none', borderStyle: 'none', color: 'inherit', font: 'inherit',
          fontWeight: 'bold', cursor: 'pointer', padding: '0', boxShadow: 'none',
        });
        header.title = 'Sort';
        header.querySelector('.sort-arrow').textContent = '\u2195';
        header.onclick = () => {
          const key = header.dataset.sort;
          ascending = sortKey === key ? !ascending : true;
          sortKey = key;
          const sorted = [...rows].sort(key === 'Number' ? byNumber : byName);
          if (!ascending) {
            sorted.reverse();
          }
          sorted.forEach((r) => table.appendChild(r.row));
          headers.forEach((h) => {
            h.querySelector('.sort-arrow').textContent = h === header ? (ascending ? '\u25B2' : '\u25BC') : '\u2195';
          });
        };
      });

      view.querySelector('#XtreamLiveOverridesForm').onsubmit = (e) => {
        Dashboard.showLoadingMsg();

        ApiClient.getPluginConfiguration(pluginId).then((config) => {
          config.LiveTvOverrides = Xtream.filter(
            data,
            overrides => Object.keys(overrides).length > 0
          );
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