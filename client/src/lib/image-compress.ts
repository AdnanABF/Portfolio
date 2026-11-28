/**
 * Makes a photo small enough for the web before it is uploaded: scaled down to `maxWidth` and saved as WebP.
 * A phone photo of several MB usually ends up at a few hundred KB, so pages load faster and uploads finish sooner.
 *
 * Only PNG, JPEG and WebP are touched. A GIF is left alone (it may be animated), and so is any image that is already
 * small. If the browser cannot do the conversion, or the result would not be smaller, the original file is used, so
 * this can never stop an upload.
 */
const SMALL_ENOUGH_BYTES = 300 * 1024;
const QUALITY = 0.82;

export async function shrinkImage(file: File, maxWidth: number): Promise<File> {
  if (!/^image\/(png|jpeg|webp)$/.test(file.type)) return file;

  let bitmap: ImageBitmap;
  try {
    // "from-image" keeps phone photos the right way up (they store their rotation separately).
    bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    return file;
  }

  try {
    const scale = Math.min(1, maxWidth / bitmap.width);
    if (scale === 1 && file.size <= SMALL_ENOUGH_BYTES) return file;

    const canvas = document.createElement("canvas");
    canvas.width = Math.round(bitmap.width * scale);
    canvas.height = Math.round(bitmap.height * scale);
    const context = canvas.getContext("2d");
    if (!context) return file;
    context.imageSmoothingQuality = "high";
    context.drawImage(bitmap, 0, 0, canvas.width, canvas.height);

    const blob = await new Promise<Blob | null>((resolve) => canvas.toBlob(resolve, "image/webp", QUALITY));
    // A browser that cannot write WebP hands back a PNG instead, which is often bigger: keep the original then.
    if (!blob || blob.type !== "image/webp" || blob.size >= file.size) return file;

    const name = file.name.replace(/\.[^.]+$/, "") || "image";
    return new File([blob], `${name}.webp`, { type: "image/webp", lastModified: Date.now() });
  } catch {
    return file;
  } finally {
    bitmap.close();
  }
}
