/** Longest side a product photo needs on a tablet card or sheet. */
const MAX_SIDE = 1200;

/**
 * A camera photo is often 4-8 MB; this redraws it at most 1200px on the long side as WebP
 * (JPEG where the browser can't encode WebP), so uploads are quick and stay under the API's 2 MB.
 * A file the browser can't decode is returned as is, for the API to refuse with its own message.
 */
export async function shrinkPhoto(file: File): Promise<Blob> {
  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file);
  } catch {
    return file;
  }
  const scale = Math.min(1, MAX_SIDE / Math.max(bitmap.width, bitmap.height));
  const canvas = document.createElement('canvas');
  canvas.width = Math.round(bitmap.width * scale);
  canvas.height = Math.round(bitmap.height * scale);
  canvas.getContext('2d')!.drawImage(bitmap, 0, 0, canvas.width, canvas.height);
  bitmap.close();

  const encode = (type: string) => new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, type, 0.85));
  // An unsupported type comes back as PNG, which is large; fall back to JPEG instead.
  const webp = await encode('image/webp');
  return webp?.type === 'image/webp' ? webp : ((await encode('image/jpeg')) ?? file);
}

/** Image files out of a drop or a file picker. */
export function imageFiles(list: FileList | null): File[] {
  return Array.from(list ?? []).filter((file) => file.type.startsWith('image/'));
}
