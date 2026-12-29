// Native Kimicu and Playgama exports supply the same browser API.
mergeInto(LibraryManager.library, {
  Kimicu_Available: function () {
    return typeof window !== 'undefined' && window.Kimicu && typeof window.Kimicu.init === 'function' ? 1 : 0;
  },

  Kimicu_Request__deps: ['$UTF8ToString', '$lengthBytesUTF8', '$stringToUTF8', 'malloc', 'free'],
  Kimicu_Request: function (id, methodPtr, argumentsPtr, callback) {
    // Strings crossing the WebAssembly boundary only live for this call.
    var action = UTF8ToString(methodPtr);
    var raw = UTF8ToString(argumentsPtr);
    var sdk = window.Kimicu;
    var state = Module['kimicuUnity'];
    if (!state) {
      state = { timers: {}, subscriptions: [], closed: false };
      Module['kimicuUnity'] = state;
    }

    // 0 = error, 1 = result, 2 = visibility, 3 = audio, 4 = room event, 5 = empty legacy string.
    function deliver(number, kind, value) {
      if (state.closed) return;
      var bytes = lengthBytesUTF8(value) + 1;
      var buffer = _malloc(bytes);
      try {
        stringToUTF8(value, buffer, bytes);
        {{{ makeDynCall('viii', 'callback') }}}(number, kind, buffer);
      } finally {
        _free(buffer);
      }
    }

    function complete(kind, value) {
      if (state.closed || !Object.prototype.hasOwnProperty.call(state.timers, id)) return;
      clearTimeout(state.timers[id]);
      delete state.timers[id];
      deliver(id, kind, value);
    }
    function failure(error) {
      complete(0, String((error && error.message) || error || 'Kimicu request failed'));
    }
    function encoded(value) {
      return value == null ? '' : JSON.stringify(value);
    }
    function room(value) {
      if (!value) return null;
      return {
        code: value.code, game: value.game, version: value.version, mode: value.mode,
        maxPlayers: value.maxPlayers, playerId: value.playerId, hostId: value.hostId,
        isHost: value.isHost, players: value.players, snapshotJson: encoded(value.snapshot)
      };
    }
    function bind() {
      if (state.subscriptions.length) return;
      state.subscriptions.push(sdk.on('visibility', function (value) {
        state.paused = !!value.paused;
        state.sound = !!value.sound;
        deliver(0, 2, encoded({ paused: state.paused, sound: state.sound }));
      }));
      state.subscriptions.push(sdk.on('sound', function (value) {
        state.sound = !!value;
        deliver(0, 3, state.sound ? 'true' : 'false');
      }));
      if (!sdk.rooms || !sdk.rooms.on) return;
      ['state', 'message', 'snapshot', 'host', 'connection', 'left'].forEach(function (name) {
        state.subscriptions.push(sdk.rooms.on(name, function (value) {
          var event = { name: name };
          if (name === 'state') event.state = room(value);
          else if (name === 'message' || name === 'snapshot') {
            event.from = value.from;
            if (name === 'message') event.type = value.type;
            event.dataJson = encoded(value.data);
          } else if (name === 'host') {
            event.hostId = value.hostId;
            event.isHost = !!value.isHost;
            event.snapshotJson = encoded(value.snapshot);
          } else if (name === 'connection') event.status = value.status;
          else event.reason = value.reason;
          deliver(0, 4, encoded(event));
        }));
      });
    }
    function invoke(p) {
      if (!sdk || !sdk.init) throw new Error('Kimicu SDK is not loaded.');
      switch (action) {
        case 'init':
          bind();
          return sdk.init();
        case 'progress': return sdk.progress(p.percent);
        case 'ready': return sdk.ready();
        case 'start': return sdk.start();
        case 'finish': return sdk.finish(p.score);
        case 'storage.readPlaygama':
          if (typeof sdk.storage.readPlaygama !== 'function')
            throw new Error('Update the Kimicu browser SDK to read a previous Playgama save.');
          return sdk.storage.readPlaygama(p.name);
        case 'storage.get': return sdk.storage.get();
        case 'storage.set': return sdk.storage.set(JSON.parse(p.dataJson));
        case 'analytics.event': {
          var options = {};
          if (p.hasLevel) options.level = p.level;
          if (p.hasValue) options.value = p.value;
          return sdk.analytics.event(p.name, options);
        }
        case 'analytics.progress': return sdk.analytics.progress(p.name, p.level, p.hasValue ? p.value : undefined);
        case 'coins.balance': return sdk.coins.balance();
        case 'ads.interstitial': return sdk.ads.interstitial(p.placement || undefined);
        case 'ads.rewarded': return sdk.ads.rewarded(p.placement || undefined);
        case 'rooms.create':
        case 'rooms.quick': {
          var optionsRoom = { maxPlayers: p.maxPlayers, mode: p.mode, version: p.version };
          return action === 'rooms.create' ? sdk.rooms.create(optionsRoom) : sdk.rooms.quick(optionsRoom);
        }
        case 'rooms.join': return sdk.rooms.join({ code: p.code, version: p.version });
        case 'rooms.state': return sdk.rooms.state();
        case 'rooms.send': return sdk.rooms.send({ type: p.name, data: JSON.parse(p.dataJson), to: p.to });
        case 'rooms.snapshot': return sdk.rooms.snapshot({ data: JSON.parse(p.dataJson) });
        case 'rooms.leave': return sdk.rooms.leave();
        case 'rooms.inviteLink': return sdk.rooms.inviteLink();
        case 'rooms.invite': return sdk.rooms.invite();
        default: throw new Error('Unknown Kimicu request.');
      }
    }

    var timeout = action.indexOf('ads.') === 0 ? 210000 : 30000;
    state.timers[id] = setTimeout(function () { failure(new Error('Kimicu timeout: ' + action)); }, timeout);
    try {
      Promise.resolve(invoke(JSON.parse(raw))).then(function (value) {
        if (state.closed) return;
        if (action === 'init') {
          var info = {};
          Object.keys(value).forEach(function (key) { info[key] = value[key]; });
          info.inviteCode = sdk.rooms && sdk.rooms.inviteCode || '';
          info.paused = document.hidden || (state.paused === undefined ? !!value.paused : state.paused);
          info.sound = !info.paused && (state.sound === undefined ? !!value.sound : state.sound);
          value = info;
        } else if (/^rooms\.(create|quick|join|state)$/.test(action)) {
          value = room(value);
        }
        if (action === 'storage.readPlaygama' && value != null && typeof value !== 'string')
          throw new Error('Unexpected Playgama save type.');
        if (action === 'storage.readPlaygama' && value === '') return complete(5, '');
        var rawText = action === 'rooms.inviteLink' || action === 'storage.readPlaygama';
        complete(1, rawText ? value || '' : encoded(value));
      }).catch(failure);
    } catch (error) {
      failure(error);
    }
  },

  Kimicu_Shutdown: function () {
    var state = Module['kimicuUnity'];
    if (!state) return;
    state.closed = true;
    delete Module['kimicuUnity'];
    Object.keys(state.timers).forEach(function (id) { clearTimeout(state.timers[id]); });
    state.timers = {};
    state.subscriptions.forEach(function (off) {
      try { off(); } catch (error) { console.error(error); }
    });
    state.subscriptions = [];
  }
});
