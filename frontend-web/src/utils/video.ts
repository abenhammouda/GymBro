/** Adresse d'intégration YouTube (vidéos et Shorts), null si ce n'est pas un lien YouTube. */
export const getYouTubeEmbedUrl = (url?: string | null): string | null => {
    const match = url?.match(/(?:youtu\.be\/|\/v\/|\/u\/\w\/|embed\/|watch\?v=|&v=|shorts\/)([\w-]{11})(?![\w-])/);
    return match ? `https://www.youtube.com/embed/${match[1]}` : null;
};
