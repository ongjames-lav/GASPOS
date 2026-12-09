/// <reference types="vite/client" />

// Chrome's Shape Detection API; not in lib.dom.
interface DetectedBarcode {
  rawValue: string;
}
declare class BarcodeDetector {
  constructor(options?: { formats?: string[] });
  detect(source: CanvasImageSource): Promise<DetectedBarcode[]>;
}

// Web NFC (Chrome on Android, secure pages only); not in lib.dom.
interface NDEFReadingEvent extends Event {
  /** The card's id as colon-separated hex ("04:a1:b2:..."); empty for a tag that hides it. */
  serialNumber: string;
}
declare class NDEFReader extends EventTarget {
  scan(options?: { signal?: AbortSignal }): Promise<void>;
  onreading: ((event: NDEFReadingEvent) => void) | null;
  onreadingerror: ((event: Event) => void) | null;
}
