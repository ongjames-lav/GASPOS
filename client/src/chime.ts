/** Two short notes. A browser keeps sound silent until the person has tapped the page once. */
export function chime() {
  try {
    const Context = window.AudioContext ?? (window as unknown as { webkitAudioContext: typeof AudioContext }).webkitAudioContext;
    const context = new Context();
    const note = (frequency: number, at: number) => {
      const tone = context.createOscillator();
      const volume = context.createGain();
      tone.frequency.value = frequency;
      volume.gain.setValueAtTime(0.0001, context.currentTime + at);
      volume.gain.exponentialRampToValueAtTime(0.25, context.currentTime + at + 0.02);
      volume.gain.exponentialRampToValueAtTime(0.0001, context.currentTime + at + 0.3);
      tone.connect(volume);
      volume.connect(context.destination);
      tone.start(context.currentTime + at);
      tone.stop(context.currentTime + at + 0.32);
    };
    note(880, 0);
    note(1175, 0.18);
    window.setTimeout(() => void context.close(), 900);
  } catch {
    // A browser that refuses sound still shows what happened.
  }
}
