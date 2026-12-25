import React, { useState } from 'react';
import { Send } from 'lucide-react';
import './MessageInput.css';

interface MessageInputProps {
    onSendMessage: (messageText: string) => Promise<boolean>;
}

const MessageInput: React.FC<MessageInputProps> = ({ onSendMessage }) => {
    const [messageText, setMessageText] = useState('');
    const [isSending, setIsSending] = useState(false);

    const handleSubmit = async (e: React.FormEvent) => {
        e.preventDefault();

        const trimmedText = messageText.trim();
        if (!trimmedText || isSending) return;

        setIsSending(true);
        // Texte modifié pendant l'envoi : on ne l'efface pas.
        if (await onSendMessage(trimmedText)) setMessageText(current => (current === messageText ? '' : current));
        setIsSending(false);
    };

    const handleKeyDown = (e: React.KeyboardEvent<HTMLTextAreaElement>) => {
        if (e.key === 'Enter' && !e.shiftKey && !e.nativeEvent.isComposing) handleSubmit(e);
    };

    return (
        <form className="message-input" onSubmit={handleSubmit}>
            <textarea
                className="message-input__textarea"
                placeholder="Type a message..."
                aria-label="Message"
                value={messageText}
                onChange={e => setMessageText(e.target.value)}
                onKeyDown={handleKeyDown}
                rows={1}
                maxLength={5000}
            />
            <button
                type="submit"
                className="message-input__send-btn"
                aria-label="Envoyer"
                disabled={!messageText.trim() || isSending}
            >
                <Send size={20} />
            </button>
        </form>
    );
};

export default MessageInput;
