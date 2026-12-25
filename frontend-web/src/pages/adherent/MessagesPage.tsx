import React, { useCallback, useEffect, useLayoutEffect, useRef, useState } from 'react';
import { isAxiosError } from 'axios';
import { format, isToday, isYesterday } from 'date-fns';
import { Send } from 'lucide-react';
import AdherentLayout from '../../components/adherent/AdherentLayout';
import { LoadError, Loading, NoCoach } from '../../components/adherent/Parts';
import { longDay } from '../../components/adherent/week';
import { addMessage } from '../../components/ChatPopup/chat';
import { mySpaceService } from '../../services/mySpace.service';
import type { MyConversation } from '../../services/mySpace.service';
import signalRService from '../../services/signalr.service';
import type { Message } from '../../types';

const dayLabel = (date: Date) => (isToday(date) ? 'Aujourd’hui' : isYesterday(date) ? 'Hier' : longDay(date));

const MessagesPage: React.FC = () => {
    const [conversation, setConversation] = useState<MyConversation | null>(null);
    const [failed, setFailed] = useState(false);
    const [text, setText] = useState('');
    const [sending, setSending] = useState(false);
    const [error, setError] = useState('');
    const [loadingOlder, setLoadingOlder] = useState(false);
    const list = useRef<HTMLDivElement>(null);
    const heightBefore = useRef<number | null>(null); // hauteur avant l'ajout de messages anciens en haut
    const atBottom = useRef(true);

    const load = useCallback(async () => {
        try {
            const fresh = await mySpaceService.getMessages();
            setFailed(false);
            setConversation(fresh);
            const hasUnread = fresh.messages.some(m => m.senderType === 'Coach' && !m.isRead);
            if (hasUnread && document.visibilityState === 'visible') await mySpaceService.markMessagesRead().catch(() => { /* au prochain passage */ });
        } catch {
            setFailed(true);
        }
    }, []);

    useEffect(() => {
        const onMessage = (message: Message) => {
            setConversation(c => c && { ...c, messages: addMessage(c.messages, message) });
            if (message.senderType === 'Coach' && document.visibilityState === 'visible') mySpaceService.markMessagesRead().catch(() => { /* idem */ });
        };
        const onRead = ({ reader }: { reader: string }) => setConversation(c => c && {
            ...c, messages: c.messages.map(m => (m.senderType === reader ? m : { ...m, isRead: true })),
        });
        const onVisible = () => { if (document.visibilityState === 'visible') load(); };
        const stops = [
            signalRService.on('ReceiveMessage', onMessage),
            signalRService.on('ConversationRead', onRead),
            signalRService.on('Reconnected', load),
        ];
        document.addEventListener('visibilitychange', onVisible);
        load();
        return () => {
            stops.forEach(stop => stop());
            document.removeEventListener('visibilitychange', onVisible);
        };
    }, [load]);

    const messages = conversation?.messages;
    const last = messages?.at(-1);
    const lastId = last?.messageId;
    const lastIsMine = last?.senderType === 'Adherent';
    const firstId = messages?.[0]?.messageId;

    // Nouveau message : on descend, sauf si l'adhérent relit plus haut. Messages anciens ajoutés en haut : la lecture ne bouge pas.
    useLayoutEffect(() => {
        const el = list.current;
        if (!el) return;
        if (heightBefore.current !== null) el.scrollTop += el.scrollHeight - heightBefore.current;
        else if (atBottom.current || lastIsMine) el.scrollTop = el.scrollHeight;
        heightBefore.current = null;
    }, [firstId, lastId, lastIsMine]);

    // La zone de saisie qui grandit ne doit pas cacher le dernier message.
    const ready = !!conversation?.coach;
    useEffect(() => {
        const el = list.current;
        if (!el) return;
        const observer = new ResizeObserver(() => { if (atBottom.current) el.scrollTop = el.scrollHeight; });
        observer.observe(el);
        return () => observer.disconnect();
    }, [ready]);

    const loadOlder = async () => {
        if (!firstId) return;
        setLoadingOlder(true);
        try {
            const older = await mySpaceService.getMessages(firstId);
            heightBefore.current = list.current?.scrollHeight ?? null;
            setConversation(c => c && { ...c, hasOlder: older.hasOlder, messages: [...older.messages, ...c.messages] });
        } catch {
            setError('Les messages plus anciens n’ont pas pu être chargés. Réessaie.');
        } finally {
            setLoadingOlder(false);
        }
    };

    const send = async (e: React.FormEvent) => {
        e.preventDefault();
        const message = text.trim();
        if (!message || sending) return;
        setSending(true);
        setError('');
        try {
            const sent = await mySpaceService.sendMessage(message);
            setText(current => (current === text ? '' : current));
            setConversation(c => c && { ...c, messages: addMessage(c.messages, sent) });
        } catch (err) {
            if (isAxiosError(err) && err.response?.status === 409) load(); // le suivi vient de se terminer
            else setError('Ton message n’est pas parti. Vérifie ta connexion, puis réessaie.');
        } finally {
            setSending(false);
        }
    };

    const onKeyDown = (e: React.KeyboardEvent<HTMLTextAreaElement>) => {
        // Sur un écran tactile, Entrée va à la ligne : on envoie avec le bouton.
        if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing && !window.matchMedia('(pointer: coarse)').matches) send(e);
    };

    const content = () => {
        if (!conversation) return failed ? <LoadError onRetry={() => { setFailed(false); load(); }} /> : <Loading />;
        if (!conversation.coach) return <NoCoach />;
        const coach = conversation.coach.name;
        const lastSeen = conversation.messages.filter(m => m.senderType === 'Adherent' && m.isRead).at(-1)?.messageId;

        return (
            <section className="adh-card adh-chat" aria-label={`Conversation avec ${coach}`}>
                <div className="adh-chat__list" ref={list} role="log" tabIndex={0}
                    onScroll={({ currentTarget: el }) => { atBottom.current = el.scrollHeight - el.scrollTop - el.clientHeight < 60; }}>
                    {conversation.hasOlder && (
                        <button type="button" className="adh-link adh-chat__older" onClick={loadOlder} disabled={loadingOlder}>
                            {loadingOlder ? 'Chargement…' : 'Voir les messages plus anciens'}
                        </button>
                    )}
                    {conversation.messages.length === 0 && <p className="adh-muted adh-chat__empty">Écris ton premier message à {coach}.</p>}
                    {conversation.messages.map((m, i, all) => {
                        const date = new Date(m.sentAt);
                        const mine = m.senderType === 'Adherent';
                        const newDay = i === 0 || new Date(all[i - 1].sentAt).toDateString() !== date.toDateString();
                        return (
                            <React.Fragment key={m.messageId}>
                                {newDay && <p className="adh-chat__day">{dayLabel(date)}</p>}
                                <div className={`adh-bubble${mine ? ' adh-bubble--mine' : ''}`}>
                                    <p><span className="adh-sr">{mine ? 'Toi : ' : `${coach} : `}</span>{m.messageText}</p>
                                    <small>{format(date, 'HH:mm')}{m.messageId === lastSeen && ' · Lu'}</small>
                                </div>
                            </React.Fragment>
                        );
                    })}
                </div>
                {error && <p className="adh-chat__error" role="alert">{error}</p>}
                <form className="adh-chat__form" onSubmit={send}>
                    <textarea rows={1} maxLength={5000} value={text} aria-label={`Message à ${coach}`} placeholder="Écris ton message"
                        onChange={e => setText(e.target.value)} onKeyDown={onKeyDown} />
                    <button type="submit" aria-label="Envoyer" disabled={!text.trim() || sending}><Send size={20} aria-hidden /></button>
                </form>
            </section>
        );
    };

    return <AdherentLayout title="Messages" subtitle={conversation?.coach && `Avec ${conversation.coach.name}, ton coach`}>{content()}</AdherentLayout>;
};

export default MessagesPage;
