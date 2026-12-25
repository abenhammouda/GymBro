import React, { useCallback, useEffect, useRef, useState } from 'react';
import { MessageCircle, X, Minimize2 } from 'lucide-react';
import ConversationList from './ConversationList';
import MessageList from './MessageList';
import messageService from '../../services/message.service';
import signalRService from '../../services/signalr.service';
import { useAuth } from '../../contexts/AuthContext';
import { OPEN_CHAT, addMessage } from './chat';
import type { Conversation, Message } from '../../types';
import './ChatPopup.css';

const errorText = (error: unknown, fallback: string) => (error instanceof Error ? error.message : fallback);

/** Messagerie du coach, sur toutes ses pages. */
const ChatPopup: React.FC = () => {
    const { user } = useAuth();
    const [isOpen, setIsOpen] = useState(false);
    const [isMinimized, setIsMinimized] = useState(false);
    const [conversations, setConversations] = useState<Conversation[]>([]);
    const [selected, setSelected] = useState<Conversation | null>(null);
    const [messages, setMessages] = useState<Message[]>([]);
    const [isLoading, setIsLoading] = useState(false);
    const [error, setError] = useState('');

    const unreadCount = conversations.reduce((total, c) => total + (c.unreadCount ?? 0), 0);

    // Conversation réellement sous les yeux du coach, lue par les événements en direct.
    const visibleId = useRef<number | null>(null);
    const selectedId = useRef<number | null>(null);
    useEffect(() => {
        selectedId.current = selected?.conversationId ?? null;
        visibleId.current = isOpen && !isMinimized ? selectedId.current : null;
    }, [selected, isOpen, isMinimized]);

    const loadConversations = useCallback(async () => {
        try {
            const list = await messageService.getConversations();
            setConversations(list);
            return list;
        } catch (e) {
            console.error('Failed to load conversations:', e);
            return [];
        }
    }, []);

    const markRead = useCallback((id: number) => {
        messageService.markConversationAsRead(id).catch(() => { /* réessayé à la prochaine ouverture */ });
    }, []);

    const openConversation = useCallback(async (conversation: Conversation) => {
        setSelected(conversation);
        setMessages([]);
        setError('');
        setIsLoading(true);
        selectedId.current = conversation.conversationId;
        try {
            const list = await messageService.getMessages(conversation.conversationId);
            if (selectedId.current !== conversation.conversationId) return; // une autre a été ouverte entre-temps
            setMessages(list);
            markRead(conversation.conversationId);
        } catch (e) {
            setError(errorText(e, 'Failed to load conversation'));
        } finally {
            setIsLoading(false);
        }
    }, [markRead]);

    useEffect(() => {
        const onMessage = (message: Message) => {
            if (message.conversationId === selectedId.current) setMessages(list => addMessage(list, message));
            if (message.senderType !== 'Coach' && message.conversationId === visibleId.current && document.visibilityState === 'visible')
                markRead(message.conversationId);
            loadConversations();
        };
        const onRead = ({ conversationId, reader }: { conversationId: number; reader: string }) => {
            if (conversationId === selectedId.current)
                setMessages(list => list.map(m => (m.senderType === reader ? m : { ...m, isRead: true })));
            if (reader === 'Coach') loadConversations();
        };
        const onMessageRead = ({ messageId }: { messageId: number }) =>
            setMessages(list => list.map(m => (m.messageId === messageId ? { ...m, isRead: true } : m)));
        // Retour sur l'onglet ou connexion rétablie : ce qui est arrivé entre-temps est rechargé, puis marqué lu.
        const catchUp = async () => {
            loadConversations();
            const id = selectedId.current;
            if (id === null) return;
            try {
                const list = await messageService.getMessages(id);
                if (selectedId.current !== id) return;
                setMessages(list);
                if (visibleId.current === id && document.visibilityState === 'visible') markRead(id);
            } catch { /* la prochaine reconnexion réessaiera */ }
        };
        const onVisible = () => { if (document.visibilityState === 'visible') catchUp(); };

        const stops = [
            signalRService.on('ReceiveMessage', onMessage),
            signalRService.on('ConversationRead', onRead),
            signalRService.on('MessageRead', onMessageRead),
            signalRService.on('Reconnected', catchUp),
        ];
        document.addEventListener('visibilitychange', onVisible);
        signalRService.connect();
        loadConversations();
        return () => {
            stops.forEach(stop => stop());
            document.removeEventListener('visibilitychange', onVisible);
        };
    }, [loadConversations, markRead]);

    // « Écrire » depuis la fiche d'un client : la conversation est créée si besoin.
    const coachId = user?.coachId;
    useEffect(() => {
        const onOpen = async (event: Event) => {
            if (!coachId) return;
            setIsOpen(true);
            setIsMinimized(false);
            setSelected(null);
            setError('');
            try {
                const { conversationId } = await messageService.getOrCreateConversation(coachId, (event as CustomEvent<number>).detail);
                const conversation = (await loadConversations()).find(c => c.conversationId === conversationId);
                if (conversation) await openConversation(conversation);
            } catch (e) {
                setError(errorText(e, 'Failed to load conversation'));
            }
        };
        window.addEventListener(OPEN_CHAT, onOpen);
        return () => window.removeEventListener(OPEN_CHAT, onOpen);
    }, [coachId, loadConversations, openConversation]);

    /** Vrai si le message est parti ; sinon le texte reste dans le champ. */
    const handleSendMessage = async (messageText: string): Promise<boolean> => {
        if (!selected) return false;
        setError('');
        try {
            const message = await messageService.sendMessage({ conversationId: selected.conversationId, messageText });
            if (selectedId.current === message.conversationId) setMessages(list => addMessage(list, message));
            return true;
        } catch (e) {
            setError(errorText(e, 'Failed to send message'));
            loadConversations();
            return false;
        }
    };

    const handleBack = () => {
        setSelected(null);
        setMessages([]);
        setError('');
        loadConversations();
    };

    const closePopup = () => {
        setIsOpen(false);
        setIsMinimized(false);
        setSelected(null);
        setMessages([]);
        setError('');
    };

    const canWrite = conversations.find(c => c.conversationId === selected?.conversationId)?.canWrite ?? selected?.canWrite;

    return (
        <>
            {/* Floating Chat Button */}
            <button className="chat-popup__button" onClick={isOpen ? closePopup : () => setIsOpen(true)}
                aria-label={unreadCount > 0 ? `Messages, ${unreadCount} non lus` : 'Messages'}>
                <MessageCircle size={24} />
                {unreadCount > 0 && (
                    <span className="chat-popup__badge">{unreadCount > 99 ? '99+' : unreadCount}</span>
                )}
            </button>

            {/* Chat Popup */}
            {isOpen && (
                <div className={`chat-popup__container ${isMinimized ? 'chat-popup__container--minimized' : ''}`}>
                    {/* Header */}
                    <div className="chat-popup__header">
                        <div className="chat-popup__header-title">
                            <MessageCircle size={20} />
                            <span>{selected ? selected.participantName : 'Messages'}</span>
                        </div>
                        <div className="chat-popup__header-actions">
                            <button onClick={() => setIsMinimized(!isMinimized)} className="chat-popup__header-btn" aria-label="Réduire">
                                <Minimize2 size={18} />
                            </button>
                            <button onClick={closePopup} className="chat-popup__header-btn" aria-label="Fermer">
                                <X size={18} />
                            </button>
                        </div>
                    </div>

                    {/* Content */}
                    {!isMinimized && (
                        <div className="chat-popup__content">
                            {error && <div className="chat-popup__error" role="alert">{error}</div>}

                            {isLoading ? (
                                <div className="chat-popup__loading">Loading...</div>
                            ) : selected ? (
                                <MessageList
                                    key={selected.conversationId}
                                    messages={messages}
                                    canWrite={canWrite !== false}
                                    onSendMessage={handleSendMessage}
                                    onBack={handleBack}
                                />
                            ) : (
                                <ConversationList
                                    conversations={conversations}
                                    onSelectConversation={openConversation}
                                />
                            )}
                        </div>
                    )}
                </div>
            )}
        </>
    );
};

export default ChatPopup;
