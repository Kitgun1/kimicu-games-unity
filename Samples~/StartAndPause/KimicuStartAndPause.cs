using System;
using UnityEngine;
using UnityEngine.Events;

namespace Kimicu.Games.Samples
{
    // Attach once to the first interactive menu. Connect the events in the Inspector.
    public sealed class KimicuStartAndPause : MonoBehaviour
    {
        public UnityEvent<bool> pauseRequested = new UnityEvent<bool>();
        public UnityEvent<bool> soundAllowed = new UnityEvent<bool>();
        public UnityEvent connected = new UnityEvent();

        private async void Start()
        {
            if (!KimicuSdk.IsAvailable) return;
            try
            {
                var session = await KimicuSdk.InitAsync();
                if (this == null) return;
                KimicuSdk.VisibilityChanged += OnVisibility;
                KimicuSdk.SoundChanged += OnSound;
                OnVisibility(session.paused, session.sound);
                connected.Invoke();
                // If you have an asynchronous loading step, move ReadyAsync to its completion.
                await KimicuSdk.ReadyAsync();
            }
            catch (Exception error)
            {
                if (this != null) Debug.LogException(error, this);
            }
        }

        private void OnVisibility(bool paused, bool sound)
        {
            pauseRequested.Invoke(paused);
            soundAllowed.Invoke(!paused && sound);
        }

        private void OnSound(bool sound)
        {
            soundAllowed.Invoke(KimicuSdk.Current != null && !KimicuSdk.Current.paused && sound);
        }

        private void OnDestroy()
        {
            KimicuSdk.VisibilityChanged -= OnVisibility;
            KimicuSdk.SoundChanged -= OnSound;
        }
    }
}
