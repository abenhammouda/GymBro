import type { Message } from '../../types';

export const OPEN_CHAT = 'coachflow:open-chat';

/** Ouvre la messagerie du coach sur cet adhérent, depuis n'importe quelle page. */
export const openChatWith = (adherentId: number) => window.dispatchEvent(new CustomEvent(OPEN_CHAT, { detail: adherentId }));

/** Un message arrive deux fois à son auteur (réponse de l'API et événement en direct) : gardé une seule fois. */
export const addMessage = (list: Message[], message: Message): Message[] =>
    (list.some(m => m.messageId === message.messageId) ? list : [...list, message].sort((a, b) => a.messageId - b.messageId));
