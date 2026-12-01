// Reduce una foto ya guardada a un JPEG pequeño, para mandarla al rival por el relé.

async function decode(blob) {
    if (window.createImageBitmap) {
        try {
            return await createImageBitmap(blob);
        } catch { /* se intenta con <img> */ }
    }

    const url = URL.createObjectURL(blob);
    try {
        const img = new Image();
        img.src = url;
        await img.decode();
        return img;
    } finally {
        URL.revokeObjectURL(url);
    }
}

// Devuelve los bytes del JPEG, o null si la foto no se puede leer.
export async function shrink(bytes, type, maxSide, quality) {
    let image;
    try {
        image = await decode(new Blob([bytes], { type }));
    } catch {
        return null;
    }

    const w = image.width || image.naturalWidth, h = image.height || image.naturalHeight;
    if (!w || !h) return null;
    const ratio = Math.min(1, maxSide / Math.max(w, h));
    const canvas = document.createElement('canvas');
    canvas.width = Math.max(1, Math.round(w * ratio));
    canvas.height = Math.max(1, Math.round(h * ratio));
    const ctx = canvas.getContext('2d');
    ctx.imageSmoothingQuality = 'high';
    ctx.drawImage(image, 0, 0, canvas.width, canvas.height);
    image.close?.();

    const blob = await new Promise(resolve => canvas.toBlob(resolve, 'image/jpeg', quality));
    return blob ? new Uint8Array(await blob.arrayBuffer()) : null;
}
